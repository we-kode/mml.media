using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Recordings;
using Moq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Recordings;

/// <summary>
/// Indexes generated files with the local ffmpeg. The tests are skipped, if ffmpeg is not installed.
/// </summary>
public sealed class IndexServiceTests : IDisposable
{
  private const string Records = "/records";
  private static readonly byte[] jpeg = [0xFF, 0xD8, 0xFF, 1];
  private readonly string name = Guid.NewGuid().ToString("N");
  private readonly bool createdRecords = !Directory.Exists(Records);
  private readonly Mock<ISettingRepository> settings = new();
  private readonly Mock<IGenreRepository> genres = new();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<ICoverRepository> covers = new();
  private readonly Mock<ICoverLoader> coverLoader = new();
  private RecordMetaData? saved;

  private string Folder => Path.Combine("/tmp/records", name);

  public IndexServiceTests()
  {
    settings.Setup(s => s.Get("CompressionRate", It.IsAny<string>())).Returns(string.Empty);
    Directory.CreateDirectory(Folder);
    Directory.CreateDirectory(Records);
  }

  public void Dispose()
  {
    Directory.Delete(Folder, true);
    if (saved != null)
    {
      File.Delete(Path.Combine(Records, saved.Checksum));
    }

    if (createdRecords)
    {
      Directory.Delete(Records);
    }
  }

  private IndexService Create()
  {
    var service = new Mock<IRecordService>();
    service.Setup(s => s.SaveMetaData(It.IsAny<RecordMetaData>(), It.IsAny<List<Guid>>())).Callback((RecordMetaData data, List<Guid> _) => saved = data).Returns(Task.CompletedTask);
    return new IndexService(settings.Object, records.Object, service.Object, genres.Object, coverLoader.Object, covers.Object, new AudioConverter(),
      Mock.Of<IFederationSyncService>(), Mock.Of<IRecordPeaksService>());
  }

  // noise at random, so no two files are equal
  private async Task<AudioProbe> Index(string file, UploadTags? tags, params string[] arguments)
  {
    var start = new ProcessStartInfo("ffmpeg", ["-loglevel", "error", "-f", "lavfi", "-i", "anoisesrc=duration=2", "-ac", "2", "-metadata", "title=File title", "-metadata", "genre=Song", "-metadata", "track=5",
      .. arguments, "-y", Path.Combine(Folder, file)]);
    try
    {
      using var process = Process.Start(start)!;
      await process.WaitForExitAsync(TestContext.Current.CancellationToken);
      Assert.Equal(0, process.ExitCode);
    }
    catch (Win32Exception)
    {
      Assert.Skip("ffmpeg is not installed.");
    }

    await Create().IndexFile(Path.Combine(name, file), new DateTime(2024, 5, 1, 12, 0, 0, DateTimeKind.Utc), [], tags);
    Assert.False(File.Exists(Path.Combine(Folder, file)));
    return (await new AudioConverter().Probe(Path.Combine(Records, saved!.Checksum), CancellationToken.None))!;
  }

  [Theory]
  [InlineData(null, "", 192)]
  [InlineData(null, "64", 64)]
  [InlineData(96, "64", 96)]
  public async Task RawFilesAreConvertedWithTheCompressionRules(int? genre, string setting, int expected)
  {
    genres.Setup(g => g.Bitrate("Song")).Returns(genre);
    settings.Setup(s => s.Get("CompressionRate", It.IsAny<string>())).Returns(setting);

    var stored = await Index("a.wav", null);

    Assert.Equal(("mp3", expected), (stored.Codec, stored.BitRateKbs));
    Assert.Equal(expected, saved!.Bitrate);
    Assert.InRange(saved.Duration.TotalSeconds, 1.9, 2.1);
    Assert.Equal(("File title", "Song", 5, "a"), (saved.Title, saved.Genre, saved.TrackNumber, saved.OriginalFileName));
    Assert.Equal(new DateTime(2024, 5, 1, 12, 0, 0, DateTimeKind.Utc), saved.Date);
    Assert.Null(stored.Tag("title"));
  }

  [Fact]
  public async Task FilesWithLowQualityAreNotInflated()
  {
    var stored = await Index("a.ogg", null, "-c:a", "libopus", "-b:a", "48k");

    Assert.Equal(128, stored.BitRateKbs);
  }

  [Fact]
  public async Task SmallMp3FilesAreKeptWithoutTags()
  {
    var stored = await Index("a.mp3", null, "-b:a", "64k");

    Assert.Equal(64, stored.BitRateKbs);
    Assert.Null(stored.Tag("title"));
    Assert.Equal(("File title", 64), (saved!.Title, saved.Bitrate));
  }

  [Fact]
  public async Task EnteredTagsReplaceThoseOfTheFile()
  {
    var coverId = Guid.NewGuid();
    covers.Setup(c => c.Get(It.IsAny<IEnumerable<Guid>>())).Returns([new Cover { CoverId = coverId, FileName = "library.jpg" }]);

    await Index("240101-a.wav", new UploadTags { Artist = "Choir", Genre = "Sermon", TrackNumber = 2, Date = new DateOnly(2026, 12, 28), CoverId = coverId });

    Assert.Null(saved!.Title);
    Assert.Equal(("Choir", "Sermon", 2, "library.jpg"), (saved.Artist, saved.Genre, saved.TrackNumber, saved.Cover));
    Assert.Equal(new DateTime(2026, 12, 28, 0, 2, 0, DateTimeKind.Local).ToUniversalTime(), saved.Date);
  }

  [Fact]
  public async Task ANewCoverIsStoredAndPreferred()
  {
    await Index("a.wav", new UploadTags { TrackNumber = 1, Date = new DateOnly(2026, 12, 28), Cover = jpeg, CoverId = Guid.NewGuid() });

    Assert.Equal(jpeg.ToFileName(), saved!.Cover);
    coverLoader.Verify(c => c.Save(jpeg, jpeg.ToFileName()));
  }

  [Fact]
  public async Task UnreadableFilesAreNotStored()
  {
    await File.WriteAllTextAsync(Path.Combine(Folder, "a.wav"), name, TestContext.Current.CancellationToken);

    await Assert.ThrowsAsync<InvalidDataException>(() => Create().IndexFile(Path.Combine(name, "a.wav"), DateTime.UtcNow, [], null));

    Assert.Null(saved);
  }
}
