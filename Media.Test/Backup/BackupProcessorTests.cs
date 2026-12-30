using Media.Application.Constants.Backup;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Backup;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Record = Media.Application.Models.Recordings.Record;

namespace Media.Test.Backup;

public sealed class BackupProcessorTests : IDisposable
{
  private const string Drive = "cifs";
  private static readonly DateTime Now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
  private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 1, 2, 3];

  // frames of an MP3 file without tags
  private static readonly byte[] Audio = [.. Enumerable.Range(0, 200).SelectMany(n => (byte[])[0xFF, 0xFB, 0x90, 0x00, .. Enumerable.Repeat((byte)(n % 7), 413)])];

  private readonly string folder = TestEnvironment.CreateTempFolder();
  private readonly string library = TestEnvironment.CreateTempFolder();
  private readonly string mounts = Path.GetTempFileName();
  private readonly Links links = new();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<IBackupService> service = new();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<ICoverLoader> covers = new();
  private readonly Record record = new(Guid.NewGuid(), "Größe Господь", TestEnvironment.Instance)
  {
    Artist = "Chor",
    Album = "Album",
    Genre = "Thema",
    Language = "Deutsch",
    TrackNumber = 106,
    Cover = "a.jpg",
    Date = new DateTime(2024, 5, 11, 0, 0, 0, DateTimeKind.Local).ToUniversalTime().AddTrack(106),
  };

  public BackupProcessorTests()
  {
    Mount(Drive);
    File.WriteAllBytes(Path.Combine(library, "audio"), Audio);
    records.Setup(r => r.TryGetRecord(record.RecordId)).Returns(record);
    records.Setup(r => r.GetFilePath(record.RecordId)).Returns(Path.Combine(library, "audio"));
    service.Setup(s => s.ConnectedDrive).Returns(Drive);
    SetRule(BackupPartType.Genre);
    covers.Setup(c => c.Load("a.jpg")).ReturnsAsync(Jpeg);
    links.Add(record.RecordId);
  }

  public void Dispose()
  {
    Directory.Delete(folder, true);
    Directory.Delete(library, true);
    File.Delete(mounts);
  }

  private void SetRule(BackupPartType last) => service.Setup(s => s.Settings()).Returns(new BackupSettings
  {
    Rule = new BackupRule
    {
      Folders = [[Part(BackupPartType.Year), Part(BackupPartType.Month, 2)], [Part(BackupPartType.Session)]],
      FileName = [Part(BackupPartType.TrackNumber, 3), new BackupPart { Type = BackupPartType.Text, Text = "_" }, Part(last)],
    },
  });

  private static BackupPart Part(BackupPartType type, int? digits = null) => new() { Type = type, Digits = digits };

  private void Mount(string fileSystem) => File.WriteAllText(mounts, $"2 1 0:5 / {folder.Replace("\\", "\\134")} rw - {fileSystem} //nas/backup rw");

  private Task Process(DateTime? now = null, IBackupTarget? target = null) => new BackupProcessor(links, target ?? new BackupFolder(new BackupOptions { Path = folder }, mounts), service.Object, records.Object, ai.Object, covers.Object,
    NullLogger<BackupProcessor>.Instance).ProcessDue(now ?? Now, TestContext.Current.CancellationToken);

  private string[] Files() => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal)];

  private string FullPath(string path = "202405/2/106_Thema.mp3") => Path.Combine(folder, path);

  private static byte[] AudioOf(string path)
  {
    using var file = TagLib.File.Create(path);
    return File.ReadAllBytes(path)[(int)file.InvariantStartPosition..(int)file.InvariantEndPosition];
  }

  [Fact]
  public async Task NewRecord_IsWrittenWithItsTags()
  {
    await Process();

    Assert.Equal(["202405/2/106_Thema.mp3"], Files());
    using (var file = TagLib.File.Create(FullPath()))
    {
      Assert.Equal(("Größe Господь", "Chor", "Album", "Thema", 106u, 2024u), (file.Tag.Title, file.Tag.FirstPerformer, file.Tag.Album, file.Tag.FirstGenre, file.Tag.Track, file.Tag.Year));
      Assert.Equal(Jpeg, Assert.Single(file.Tag.Pictures).Data.Data);
    }

    Assert.Equal(Audio, AudioOf(FullPath()));
    Assert.Equal(Audio, File.ReadAllBytes(Path.Combine(library, "audio")));
    Assert.Empty(links.Open());
    var written = File.GetLastWriteTimeUtc(FullPath());
    await Process();
    Assert.Equal(written, File.GetLastWriteTimeUtc(FullPath()));
  }

  [Fact]
  public async Task ChangedRecord_ReplacesOnlyItsTags()
  {
    await Process();

    // the file of an existing link may have a better quality than the record
    byte[] better = [.. File.ReadAllBytes(FullPath()), .. Audio];
    File.WriteAllBytes(FullPath(), better);
    using (var file = TagLib.File.Create(FullPath()))
    {
      file.Tag.Comment = "kept";
      file.RemoveTags(TagLib.TagTypes.Id3v1);
      file.Save();
    }

    links.Accept(record.RecordId, FullPath());
    (record.Title, record.Genre, record.Artist, record.Cover) = ("New", "Other", null, null);
    links.Change(record.RecordId, "2");
    await Process();

    Assert.Equal(["202405/2/106_Thema.mp3"], Files());
    using (var file = TagLib.File.Create(FullPath()))
    {
      Assert.Equal(("New", null, "Other", "kept"), (file.Tag.Title, file.Tag.FirstPerformer, file.Tag.FirstGenre, file.Tag.Comment));
      Assert.Empty(file.Tag.Pictures);
      Assert.Equal(TagLib.TagTypes.Id3v2, file.TagTypesOnDisk);
    }

    Assert.Equal([.. Audio, .. Audio], AudioOf(FullPath()));
    Assert.Empty(links.Open());
  }

  [Fact]
  public async Task FileChangedByOthers_IsNotTouched()
  {
    await Process();
    File.AppendAllText(FullPath(), "changed");
    var content = File.ReadAllBytes(FullPath());
    links.Change(record.RecordId, "2");

    await Process();

    Assert.Equal(BackupFileState.Changed, links[record.RecordId].State);
    Assert.Equal(content, File.ReadAllBytes(FullPath()));
  }

  [Fact]
  public async Task Rename_MovesTheFileWithoutReplacingOthers()
  {
    await Process();
    record.Genre = "Other";
    File.WriteAllText(FullPath("202405/2/106_Other.mp3"), "foreign");
    links.Change(record.RecordId, "2");
    links[record.RecordId].Rename = true;

    await Process();

    Assert.Equal(["202405/2/106_Other (2).mp3", "202405/2/106_Other.mp3"], Files());
    Assert.Equal("foreign", File.ReadAllText(FullPath("202405/2/106_Other.mp3")));
    using var file = TagLib.File.Create(FullPath("202405/2/106_Other (2).mp3"));
    Assert.Equal("Other", file.Tag.FirstGenre);

    links[record.RecordId].Rename = true;
    File.Delete(FullPath("202405/2/106_Other.mp3"));
    await Process();
    Assert.Equal(["202405/2/106_Other.mp3"], Files());
    Assert.Empty(links.Open());
  }

  [Fact]
  public async Task LinkedFile_GetsTheTagsAndKeepsItsNameAndAudio()
  {
    File.WriteAllBytes(FullPath("old name.mp3"), [.. Audio, .. Audio]);
    (links[record.RecordId].Path, links[record.RecordId].Fingerprint) = ("old name.mp3", string.Empty);

    await Process();

    Assert.Equal(["old name.mp3"], Files());
    Assert.Equal([.. Audio, .. Audio], AudioOf(FullPath("old name.mp3")));
    using var file = TagLib.File.Create(FullPath("old name.mp3"));
    Assert.Equal(record.Title, file.Tag.Title);
    Assert.Empty(links.Open());
  }

  [Fact]
  public async Task MissingFile_IsNotCreatedAgain()
  {
    await Process();
    File.Delete(FullPath());
    links.Change(record.RecordId, "2");

    await Process();

    Assert.Equal(BackupFileState.Missing, links[record.RecordId].State);
    Assert.Empty(Files());
  }

  [Fact]
  public async Task UsedNames_GetANumberAndAreNeverReplaced()
  {
    Directory.CreateDirectory(FullPath("202405/2"));
    File.WriteAllText(FullPath(), "foreign");
    var other = Guid.NewGuid();
    links.Add(other);
    await links.Reserve(other, "202405/2/106_thema (2).mp3");
    links[other].State = BackupFileState.Missing;

    await Process();

    Assert.Equal(["202405/2/106_Thema (3).mp3", "202405/2/106_Thema.mp3"], Files());
    Assert.Equal("foreign", File.ReadAllText(FullPath()));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task InterruptedAttempts_AreContinued(bool update)
  {
    if (update)
    {
      await Process();
      links.Change(record.RecordId, "2");
    }

    // the service stopped after the file was written and before this was saved
    links.FailNextComplete = true;
    await Process();
    Assert.Equal(BackupErrors.Failed, links[record.RecordId].Error);
    links.Change(record.RecordId, "3");

    await Process(Now.AddHours(1));

    Assert.Equal(["202405/2/106_Thema.mp3"], Files());
    Assert.Equal(BackupFileState.Linked, links[record.RecordId].State);
    Assert.Empty(links.Open());
  }

  [Fact]
  public async Task MissingMount_WritesNothingUntilItIsBack()
  {
    Mount("ext4");
    await Process();
    Assert.Empty(Directory.GetFileSystemEntries(folder));
    Assert.Equal(0, links[record.RecordId].Attempts);

    Mount(Drive);
    await Process();
    Assert.Single(Files());
  }

  [Fact]
  public async Task StoppedBackup_GoesOnWithTheMissedChanges()
  {
    await Process();
    service.Setup(s => s.ConnectedDrive).Returns((string?)null);
    record.Title = "New";
    links.Change(record.RecordId, "2");
    await Process();
    Assert.Single(links.Open());

    service.Setup(s => s.ConnectedDrive).Returns(Drive);
    await Process();
    Assert.Empty(links.Open());
    using var file = TagLib.File.Create(FullPath());
    Assert.Equal("New", file.Tag.Title);
  }

  [Fact]
  public async Task LostDriveDuringTheTransfer_LeavesNoFile()
  {
    var target = new BackupFolder(new BackupOptions { Path = folder }, mounts);
    using var content = new CallbackStream(Audio, () => Mount("ext4"));

    await Assert.ThrowsAnyAsync<IOException>(() => target.Write(Drive, "a/b.mp3", content, false, TestContext.Current.CancellationToken));

    Assert.Empty(Files());
  }

  [Fact]
  public async Task Errors_AreRetriedWithGrowingDelay()
  {
    File.Delete(Path.Combine(library, "audio"));
    await Process();
    Assert.Equal((BackupErrors.SourceMissing, Now.AddMinutes(1)), (links[record.RecordId].Error, links[record.RecordId].NextAttemptAt));

    await Process();
    Assert.Equal(1, links[record.RecordId].Attempts);
    await Process(Now.AddMinutes(1));
    Assert.Equal(Now.AddMinutes(3), links[record.RecordId].NextAttemptAt);

    links[record.RecordId].Attempts = 2000;
    await Process(Now.AddDays(1));
    Assert.Equal(Now.AddDays(1).AddHours(6), links[record.RecordId].NextAttemptAt);
    Assert.Empty(Files());
  }

  [Fact]
  public async Task FullDisk_StopsUntilTheNextAttempt()
  {
    links.Add(Guid.NewGuid());
    var target = new Mock<IBackupTarget>();
    target.Setup(t => t.Check(Drive)).ReturnsAsync(new BackupTargetStatus(BackupTargetState.Connected));
    target.Setup(t => t.Write(Drive, It.IsAny<string>(), It.IsAny<Stream>(), false, It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("full", 28));

    await Process(target: target.Object);

    Assert.Equal(BackupErrors.DiskFull, links[record.RecordId].Error);
    target.Verify(t => t.Write(Drive, It.IsAny<string>(), It.IsAny<Stream>(), false, It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Title_IsAwaitedBeforeItIsUsedInTheName()
  {
    SetRule(BackupPartType.Title);
    links[record.RecordId].TitleFromFileName = true;
    ai.Setup(a => a.HasOpenJob(record.RecordId)).Returns(true);

    await Process();
    Assert.Empty(Files());
    Assert.Null(links[record.RecordId].Error);

    (record.Title, links[record.RecordId].TitleFromFileName) = ("Generated", false);
    await Process(Now.AddMinutes(1));
    Assert.Equal(["202405/2/106_Generated.mp3"], Files());
  }

  [Fact]
  public async Task Title_IsNotAwaitedLongerThanADay()
  {
    SetRule(BackupPartType.Title);
    links[record.RecordId].TitleFromFileName = true;
    ai.Setup(a => a.HasOpenJob(record.RecordId)).Returns(true);

    await Process(Now.AddDays(1));
    Assert.Single(Files());
  }

  [Theory]
  [InlineData(1, 1)]
  [InlineData(1439, 1439)]
  [InlineData(1440, 1439)]
  [InlineData(12345, 1439)]
  public void LargeTrackNumbers_StayOnTheDay(int track, int minutes)
  {
    var day = new DateTime(2024, 5, 11, 0, 0, 0, DateTimeKind.Local).ToUniversalTime();

    Assert.Equal(day.AddMinutes(minutes), day.AddTrack(track));
    Assert.Equal(day.AddMinutes(minutes), day.AddTrack(3).MoveTrack(3, track));
    Assert.Equal(day.AddMinutes(3), day.AddTrack(track).MoveTrack(track, 3));
    Assert.Equal(day.AddHours(7).AddSeconds(1), day.AddHours(7).AddSeconds(1).MoveTrack(track, 3));
  }

  private sealed class CallbackStream(byte[] content, Action onRead) : MemoryStream(content)
  {
    public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
      onRead();
      return base.CopyToAsync(destination, bufferSize, cancellationToken);
    }
  }

  private sealed class Link
  {
    public string Current { get; set; } = "1";
    public string? Fingerprint { get; set; }
    public string? Path { get; set; }
    public bool Rename { get; set; }
    public BackupFile? Written { get; set; }
    public BackupFileState State { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? Error { get; set; }
    public bool TitleFromFileName { get; set; }
  }

  // keeps the links in memory; the queries are tested with the database
  private sealed class Links : IBackupRepository
  {
    private readonly Dictionary<Guid, Link> links = [];

    public bool FailNextComplete { get; set; }

    public Link this[Guid id] => links[id];

    public void Add(Guid id) => links.Add(id, new Link());

    public void Change(Guid id, string fingerprint) => links[id].Current = fingerprint;

    public void Accept(Guid id, string path) => links[id].Written = new BackupFile(new FileInfo(path).Length, File.GetLastWriteTimeUtc(path));

    public IEnumerable<Guid> Open() => links.Where(l => l.Value.State == BackupFileState.Linked && (l.Value.Fingerprint != l.Value.Current || l.Value.Rename)).Select(l => l.Key);

    public Task<IList<BackupJob>> Due(DateTime now, int take) => Task.FromResult<IList<BackupJob>>([.. Open().Where(id => links[id].NextAttemptAt <= now).Take(take).Select(id => new BackupJob
    {
      RecordId = id,
      Fingerprint = links[id].Current,
      WrittenFingerprint = links[id].Fingerprint,
      Path = links[id].Path,
      Rename = links[id].Rename,
      Session = 2,
      Written = links[id].Written,
      Attempts = links[id].Attempts,
      CreatedAt = Now,
      TitleFromFileName = links[id].TitleFromFileName,
    })]);

    public Task<bool> Reserve(Guid recordId, string path)
    {
      var isFree = !Uses(recordId, path);
      links[recordId].Path = isFree ? path : links[recordId].Path;
      return Task.FromResult(isFree);
    }

    public Task<bool> IsUsed(Guid recordId, string path) => Task.FromResult(Uses(recordId, path));

    public Task Renamed(Guid recordId, string path)
    {
      (links[recordId].Path, links[recordId].Rename) = (path, false);
      return Task.CompletedTask;
    }

    public Task<BackupLink?> Get(Guid recordId) => throw new NotSupportedException();

    public Task Add(IReadOnlyCollection<Guid> recordIds) => throw new NotSupportedException();

    public Task Link(Guid recordId, string path) => throw new NotSupportedException();

    public Task Remove(Guid recordId) => throw new NotSupportedException();

    public Task Restart(Guid recordId, BackupFileState state) => throw new NotSupportedException();

    public Task<bool> RequestRename(Guid recordId) => throw new NotSupportedException();

    public Task<ISet<string>> Used(IEnumerable<string> paths) => throw new NotSupportedException();

    public Task<BackupCounts> Counts() => throw new NotSupportedException();

    private bool Uses(Guid recordId, string path) =>
      links.Any(l => l.Key != recordId && string.Equals(l.Value.Path, path, StringComparison.OrdinalIgnoreCase));

    public Task Complete(Guid recordId, string path, string fingerprint, BackupFile file)
    {
      if (FailNextComplete)
      {
        FailNextComplete = false;
        throw new InvalidOperationException("stopped");
      }

      (links[recordId].Fingerprint, links[recordId].Written) = (fingerprint, file);
      return Task.CompletedTask;
    }

    public Task<int> NextSession(DateOnly date) => Task.FromResult(1);

    public Task SetState(Guid recordId, BackupFileState state)
    {
      links[recordId].State = state;
      return Task.CompletedTask;
    }

    public Task Postpone(Guid recordId, DateTime nextAttemptAt, string? error = null)
    {
      var link = links[recordId];
      (link.NextAttemptAt, link.Error, link.Attempts) = (nextAttemptAt, error, link.Attempts + (error == null ? 0 : 1));
      return Task.CompletedTask;
    }
  }
}
