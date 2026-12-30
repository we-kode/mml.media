using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.Application.Types.Library;
using Media.DBContext.Models;
using Media.Infrastructure.IO;
using Media.Infrastructure.Repositories;
using Media.Infrastructure.Repositories.Ai;
using Media.Infrastructure.Repositories.Backup;
using Media.Infrastructure.Repositories.Recordings;
using Media.Infrastructure.Services.Backup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Album = Media.DBContext.Models.Album;
using Artist = Media.DBContext.Models.Artist;
using Genre = Media.DBContext.Models.Genre;
using Record = Media.DBContext.Models.Record;

namespace Media.Test.Database;

public class SqlBackupTests : LibraryDatabase
{
  private static readonly BackupFile File = new(5, new DateTime(2026, 12, 29, 1, 2, 3, DateTimeKind.Utc));

  private SqlBackupRepository Backups => new(Context);

  private async Task AddBackup(Record record)
  {
    using var context = Context();
    context.Add(new RecordBackup { RecordId = record.RecordId, CreatedAt = DateTime.UtcNow, Session = 2, FileName = "R_1" });
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);
  }

  private async Task<Guid[]> Due() => [.. (await Backups.Due(DateTime.UtcNow, 20)).Select(j => j.RecordId)];

  private async Task Complete(BackupJob job)
  {
    var path = job.Path ?? $"{job.RecordId}.mp3";
    await Backups.Reserve(job.RecordId, path);
    await Backups.Complete(job.RecordId, path, job.Fingerprint, File);
  }

  private async Task CompleteAll()
  {
    foreach (var job in await Backups.Due(DateTime.UtcNow, 20))
    {
      await Complete(job);
    }
  }

  [Fact]
  public async Task Due_FindsEveryChangeOfTheMetadata()
  {
    RequireDatabase();
    var (genre, other) = (await Add(new Genre { Name = "Thema" }), await Add(new Genre { Name = "Other" }));
    var artist = await Add(new Artist { Name = "Chor" });
    var album = await Add(new Album { AlbumName = "Album" });
    var cover = await Add(new Media.DBContext.Models.Cover { FileName = "a.jpg", CreatedAt = DateTime.UtcNow });
    var record = await AddRecord(genre, artist, album, "a.jpg");
    var received = await AddRecord(genre, owner: "beta");
    var unlinked = await AddRecord(genre);
    await AddBackup(record);
    await AddBackup(received);
    Assert.Equal(2, (await Due()).Length);
    await CompleteAll();
    Assert.Empty(await Due());

    async Task IsDueAfter(Func<Task> change, params Record[] expected)
    {
      await change();
      Assert.Equal(expected.Select(r => r.RecordId).Order(), (await Due()).Order());
      await CompleteAll();
      Assert.Empty(await Due());
    }

    await IsDueAfter(() => Service.Rename(LibraryType.Genres, genre.GenreId, "Renamed"), record, received);
    await IsDueAfter(() => Service.Rename(LibraryType.Artists, artist.ArtistId, "Renamed"), record);
    await IsDueAfter(() => Service.Rename(LibraryType.Albums, album.AlbumId, "Renamed"), record);
    await IsDueAfter(() => Service.Merge(LibraryType.Genres, genre.GenreId, other.GenreId), record, received);
    await IsDueAfter(() => Covers.ReplaceFile(cover.CoverId, "b.jpg"), record);
    using var context = Context();
    var records = context.Records.Where(r => r.RecordId == record.RecordId);
    await IsDueAfter(() => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Title, "New")), record);
    await IsDueAfter(() => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.TrackNumber, 7)), record);
    await IsDueAfter(() => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Date, r => r.Date.AddDays(1))), record);
    await IsDueAfter(() => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.ArtistId, (Guid?)null)), record);
    await IsDueAfter(() => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Locked, true)));
  }

  [Fact]
  public async Task Due_ReturnsTheLinkAndSkipsPostponedAndStoppedOnes()
  {
    RequireDatabase();
    var record = await AddRecord();
    await AddBackup(record);

    var job = Assert.Single(await Backups.Due(DateTime.UtcNow, 20));
    Assert.Equal((2, "R_1", null, null, null, 0), (job.Session, job.FileName, job.Path, job.Written, job.WrittenFingerprint, job.Attempts));

    await Backups.Reserve(record.RecordId, "a.mp3");
    await Backups.Postpone(record.RecordId, DateTime.UtcNow.AddMinutes(5), "FAILED");
    Assert.Empty(await Due());
    Assert.Equal(1, Assert.Single(await Backups.Due(DateTime.UtcNow.AddMinutes(6), 20)).Attempts);

    await Backups.Complete(record.RecordId, "a.mp3", "old", File);
    job = Assert.Single(await Backups.Due(DateTime.UtcNow.AddMinutes(6), 20));
    Assert.Equal((File, "old", 0), (job.Written, job.WrittenFingerprint, job.Attempts));

    await Backups.SetState(record.RecordId, BackupFileState.Changed);
    Assert.Empty(await Backups.Due(DateTime.UtcNow.AddMinutes(6), 20));
  }

  private async Task<RecordBackupState[]> States(params Record[] records) =>
    [.. await Task.WhenAll(records.Select(async r => (await Backups.Get(r.RecordId))?.State ?? RecordBackupState.None))];

  [Fact]
  public async Task States_AreTheSameInDetailsFilterAndCounts()
  {
    RequireDatabase();
    var (none, saved, waiting, renamed, changed, failed) = (await AddRecord(), await AddRecord(), await AddRecord(), await AddRecord(), await AddRecord(), await AddRecord());
    Record[] all = [none, saved, waiting, renamed, changed, failed];
    await Backups.Add([.. all.Skip(1).Select(r => r.RecordId), Guid.NewGuid()]);
    await Backups.Add([saved.RecordId]);
    foreach (var job in (await Backups.Due(DateTime.UtcNow, 20)).Where(j => j.RecordId != waiting.RecordId && j.RecordId != failed.RecordId))
    {
      await Complete(job);
    }

    Assert.False(await Backups.RequestRename(waiting.RecordId));
    Assert.True(await Backups.RequestRename(renamed.RecordId));
    await Backups.SetState(changed.RecordId, BackupFileState.Changed);
    for (var i = 0; i < SqlBackupRepository.ProblemAttempts; i++)
    {
      await Backups.Postpone(failed.RecordId, DateTime.UtcNow, "FAILED");
    }

    RecordBackupState[] expected = [RecordBackupState.None, RecordBackupState.Saved, RecordBackupState.Waiting, RecordBackupState.Waiting, RecordBackupState.Problem, RecordBackupState.Problem];
    Assert.Equal(expected, await States(all));
    var counts = await Backups.Counts();
    Assert.Equal((2, 2), (counts.Waiting, counts.Problems));
    Assert.NotNull(counts.WaitingSince);
    var records = new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>());
    foreach (var state in Enum.GetValues<RecordBackupState>())
    {
      var ids = all.Where((_, i) => expected[i] == state).Select(r => r.RecordId).ToList();
      Assert.Equal(ids.Order(), records.List(null, new TagFilter { BackupStates = [state] }, false, []).Items.Select(r => r.RecordId).Order());
      Assert.Equal(all.Length - ids.Count, records.List(null, new TagFilter { BackupStates = [state], Inverted = ["backupStates"] }, false, []).TotalCount);
    }
  }

  [Fact]
  public async Task Links_AreRestartedAndReplaced()
  {
    RequireDatabase();
    var record = await AddRecord();
    await AddBackup(record);
    await CompleteAll();

    await Backups.SetState(record.RecordId, BackupFileState.Missing);
    await Backups.Restart(record.RecordId, BackupFileState.Missing);
    var job = Assert.Single(await Backups.Due(DateTime.UtcNow, 20));
    Assert.Equal((null, null, $"{record.RecordId}.mp3"), (job.WrittenFingerprint, job.Written, job.Path));

    await CompleteAll();
    await Backups.Link(record.RecordId, "Other/File.mp3");
    job = Assert.Single(await Backups.Due(DateTime.UtcNow, 20));
    Assert.Equal((string.Empty, null, "Other/File.mp3"), (job.WrittenFingerprint, job.Written, job.Path));

    // the old file was written, while the record was linked to another one
    await Backups.Complete(record.RecordId, $"{record.RecordId}.mp3", job.Fingerprint, File);
    Assert.Equal([RecordBackupState.Waiting], await States(record));
    Assert.Equal(["other/file.mp3"], await Backups.Used(["other/FILE.mp3", "x.mp3"]));

    await Backups.Remove(record.RecordId);
    Assert.Null(await Backups.Get(record.RecordId));
  }

  [Fact]
  public async Task Service_ProtectsUsedPathsAndReportsTheRule()
  {
    RequireDatabase();
    var (first, second) = (await AddRecord(), await AddRecord());
    var target = new Mock<IBackupTarget>();
    target.Setup(t => t.Exists("cifs", "exists.mp3")).ReturnsAsync(true);
    target.Setup(t => t.List("cifs", "a")).ReturnsAsync([new("b", true), new("Used.mp3", false, 1), new("free.mp3", false, 1)]);
    var settings = Mock.Of<IBackupService>(s => s.ConnectedDrive == "cifs" && s.Settings() == new BackupSettings());
    var service = new RecordBackupService(Backups, target.Object, settings, new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>()));

    Assert.Null(await service.Get(Guid.NewGuid()));
    Assert.EndsWith("Title.mp3", (await service.Get(first.RecordId))!.RulePath);
    Assert.Equal(BackupLinkResult.InvalidPath, await service.Create(first.RecordId, "../a.mp3"));
    Assert.Equal(BackupLinkResult.InvalidPath, await service.Link(first.RecordId, "a.wav"));
    Assert.Equal(BackupLinkResult.NotFound, await service.Link(first.RecordId, "missing.mp3"));
    Assert.Equal(BackupLinkResult.Conflict, await service.Create(first.RecordId, "exists.mp3"));
    Assert.Equal(BackupLinkResult.NotFound, await service.Retry(first.RecordId));
    Assert.Equal(BackupLinkResult.Saved, await service.Create(first.RecordId, "a/used.mp3"));
    Assert.Equal(BackupLinkResult.Conflict, await service.Create(first.RecordId, "a/other.mp3"));
    Assert.Equal(BackupLinkResult.Conflict, await service.Create(second.RecordId, "A/used.mp3"));
    Assert.Equal(BackupLinkResult.Saved, await service.Link(first.RecordId, "exists.mp3"));
    Assert.Equal(BackupLinkResult.Conflict, await service.Link(second.RecordId, "Exists.mp3".ToLowerInvariant()));
    Assert.False((await service.Get(first.RecordId))!.MatchesRule);

    Assert.Null(await service.Browse("../a"));
    await service.Unlink(first.RecordId);
    Assert.Equal(BackupLinkResult.Saved, await service.Create(first.RecordId, "a/used.mp3"));
    Assert.Equal([false, true, false], (await service.Browse("a"))!.Select(e => e.IsLinked));
  }

  [Fact]
  public async Task NextSession_CountsTheSessionsOfTheLocalDay()
  {
    RequireDatabase();
    var record = await AddRecord();
    await AddBackup(record);
    var day = new DateOnly(2024, 5, 11);
    using var context = Context();
    var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
    foreach (var (date, next) in new[] { (midnight, 3), (midnight.AddMinutes(1439), 3), (midnight.AddMinutes(-1), 1), (midnight.AddDays(1), 1) })
    {
      await context.Records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Date, date), TestContext.Current.CancellationToken);
      Assert.Equal(next, await Backups.NextSession(day));
    }
  }

  [Fact]
  public async Task Reserve_KeepsPathsUniqueIgnoringTheCase()
  {
    RequireDatabase();
    var (first, second) = (await AddRecord(), await AddRecord());
    await AddBackup(first);
    await AddBackup(second);

    Assert.True(await Backups.Reserve(first.RecordId, "a/Übung.mp3"));
    Assert.True(await Backups.Reserve(first.RecordId, "a/Übung.mp3"));
    Assert.False(await Backups.Reserve(second.RecordId, "A/übung.mp3"));
    Assert.True(await Backups.Reserve(second.RecordId, "a/Übung (2).mp3"));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task SaveMetaData_LinksTheRecordOnlyOnRequest(bool requested)
  {
    RequireDatabase();
    var records = new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>());
    records.SaveMetaData(new RecordMetaData { Title = "Title", Checksum = "sum", OriginalFileName = "R_1", Date = DateTime.UtcNow, Backup = requested ? new UploadBackup(3, "Evening") : null }, []);

    var jobs = await Backups.Due(DateTime.UtcNow, 20);
    Assert.Equal(requested ? 1 : 0, jobs.Count);
    if (requested)
    {
      Assert.Equal((3, "Evening", "R_1"), (jobs[0].Session, jobs[0].SessionName, jobs[0].FileName));
      await records.RemoveRecord(jobs[0].RecordId);
      Assert.Empty(await Due());
      using var context = Context();
      Assert.Empty(context.RecordBackups);
    }
  }

  [Fact]
  public async Task Record_IsWrittenToTheBackupAndFollowsItsChanges()
  {
    RequireDatabase();
    var (folder, library, mounts) = (TestEnvironment.CreateTempFolder(), TestEnvironment.CreateTempFolder(), Path.GetTempFileName());
    await System.IO.File.WriteAllTextAsync(mounts, $"2 1 0:5 / {folder.Replace("\\", "\\134")} rw - cifs //nas/backup rw", TestContext.Current.CancellationToken);
    byte[] audio = [.. Enumerable.Repeat((byte[])[0xFF, 0xFB, 0x90, 0x00, .. new byte[413]], 100).SelectMany(frame => frame)];
    await System.IO.File.WriteAllBytesAsync(Path.Combine(library, "sum"), audio, TestContext.Current.CancellationToken);
    var records = new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>());
    records.SaveMetaData(new RecordMetaData { Title = "Title", Checksum = "sum", PhysicalFilePath = library, TrackNumber = 6, Date = new DateTime(2024, 5, 11, 12, 0, 0, DateTimeKind.Utc), Backup = new() }, []);
    var service = Mock.Of<IBackupService>(s => s.ConnectedDrive == "cifs" && s.Settings() == new BackupSettings());
    var processor = new BackupProcessor(Backups, new BackupFolder(new BackupOptions { Path = folder }, mounts), service, records, new SqlAiRepository(Context), Mock.Of<ICoverLoader>(), NullLogger<BackupProcessor>.Instance);

    await processor.ProcessDue(DateTime.UtcNow, TestContext.Current.CancellationToken);
    var file = Assert.Single(Directory.GetFiles(folder, "*", SearchOption.AllDirectories));
    Assert.Equal(Path.Combine(folder, "2024-05-11", "006 Title.mp3"), file);
    Assert.Empty(await Due());

    using (var context = Context())
    {
      await context.Records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Title, "Changed"), TestContext.Current.CancellationToken);
    }

    await processor.ProcessDue(DateTime.UtcNow, TestContext.Current.CancellationToken);
    using (var tags = TagLib.File.Create(file))
    {
      Assert.Equal("Changed", tags.Tag.Title);
    }

    // dates of the database are less precise than the ones of the file system
    Assert.Empty(await Due());
    using (var context = Context())
    {
      Assert.Equal((int)BackupFileState.Linked, context.RecordBackups.Single().State);
    }

    await records.RemoveRecord(records.GetRecordIdByChecksum("sum")!.Value);
    Assert.True(System.IO.File.Exists(file));
    Directory.Delete(folder, true);
    Directory.Delete(library, true);
    System.IO.File.Delete(mounts);
  }

  [Fact]
  public async Task List_OrdersLargeTrackNumbersOfADay()
  {
    RequireDatabase();
    var date = new DateTime(2024, 5, 11, 12, 0, 0, DateTimeKind.Utc);
    foreach (var track in new[] { 12345, 1439, 1500 })
    {
      var record = await AddRecord();
      using var context = Context();
      await context.Records.Where(r => r.RecordId == record.RecordId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Date, date).SetProperty(r => r.TrackNumber, track), TestContext.Current.CancellationToken);
    }

    var records = new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>());
    var list = records.List(null, new TagFilter(), false, []).Items;

    Assert.Equal([1439, 1500, 12345], list.Select(r => r.TrackNumber));
    Assert.Equal(1500, records.Next(list.First().RecordId, null, new TagFilter(), false, [], false, false)!.TrackNumber);
  }

  [Fact]
  public async Task Due_IsFastWithManyLinks()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Thema" });
    using (var context = Context())
    {
      await context.Database.ExecuteSqlAsync($"""
        INSERT INTO public.records (record_id, file_path, checksum, mime_type, title, date, duration, track_number, genre_id, locked, owner_instance, title_from_file_name)
        SELECT gen_random_uuid(), '/records/', n::text, 'audio/mpeg', 'Title ' || n, now(), interval '1 hour', n, {genre.GenreId}, false, 'alpha', false FROM generate_series(1, 20000) AS n
        """, TestContext.Current.CancellationToken);
      await context.Database.ExecuteSqlAsync($"""
        INSERT INTO public.record_backups (record_id, state, attempts, rename, next_attempt_at, created_at)
        SELECT r.record_id, 0, 0, false, now(), now() FROM public.records AS r
        """, TestContext.Current.CancellationToken);
      var jobs = await Backups.Due(DateTime.UtcNow.AddMinutes(1), 20000);
      await context.Database.ExecuteSqlAsync($"""
        UPDATE public.record_backups AS b SET fingerprint = w.fingerprint
        FROM unnest({jobs.Select(j => j.RecordId).ToArray()}, {jobs.Select(j => j.Fingerprint).ToArray()}) AS w (record_id, fingerprint) WHERE b.record_id = w.record_id
        """, TestContext.Current.CancellationToken);
    }

    Assert.Empty(await Due());
    var watch = Stopwatch.StartNew();
    Assert.Empty(await Backups.Due(DateTime.UtcNow.AddMinutes(1), 20));
    TestContext.Current.TestOutputHelper!.WriteLine($"{watch.ElapsedMilliseconds} ms");
    await Backups.Counts();
    watch.Restart();
    await Backups.Counts();
    TestContext.Current.TestOutputHelper!.WriteLine($"counts {watch.ElapsedMilliseconds} ms");
    var records = new SqlRecordsRepository(Context, Mock.Of<IGroupRepository>());
    records.List(null, new TagFilter { BackupStates = [RecordBackupState.Waiting] }, false, [], 0, 20);
    watch.Restart();
    records.List(null, new TagFilter { BackupStates = [RecordBackupState.Waiting] }, false, [], 0, 20);
    TestContext.Current.TestOutputHelper!.WriteLine($"filter {watch.ElapsedMilliseconds} ms");
    Assert.InRange(watch.ElapsedMilliseconds, 0, 5000);
  }
}
