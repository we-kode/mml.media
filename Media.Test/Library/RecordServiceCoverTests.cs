using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Federation;
using Media.Infrastructure.Services.Recordings;
using Moq;
using System;
using System.Threading.Tasks;
using Xunit;
using Record = Media.Application.Models.Recordings.Record;

namespace Media.Test.Library;

public class RecordServiceCoverTests
{
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<ICoverLoader> covers = new();
  private readonly Mock<ICoverRepository> library = new();
  private readonly Mock<IFederationJobRepository> jobs = new();

  public RecordServiceCoverTests()
  {
    jobs.Setup(j => j.EnqueueForOutgoingLinks(It.IsAny<Guid>(), It.IsAny<FederationJobType>())).ReturnsAsync([]);
  }

  private RecordService CreateService() => new(records.Object, new Mock<IArtistRepository>().Object, new Mock<IAlbumRepository>().Object, new Mock<IGenreRepository>().Object, new Mock<ILanguageRepository>().Object, covers.Object, library.Object, jobs.Object, new Mock<IFederationAuditLogger>().Object, new Mock<IAiJobScheduler>().Object);

  private Record AddRecord(string? cover, string owner = TestEnvironment.Instance)
  {
    var record = new Record(Guid.NewGuid(), "Title", owner) { Cover = cover };
    records.Setup(r => r.TryGetRecord(record.RecordId)).Returns(record);
    return record;
  }

  [Fact]
  public async Task Update_ReplacesCoverAndKeepsOldCoverInTheLibrary()
  {
    var record = AddRecord("old.jpg");
    byte[] cover = [0xFF, 0xD8, 0xFF, 0x01];

    await CreateService().Update(new Record(record.RecordId, "Title", string.Empty), cover);

    covers.Verify(c => c.Save(cover, cover.ToFileName()), Times.Once);
    records.Verify(r => r.Update(It.Is<Record>(u => u.Cover == cover.ToFileName()), It.IsAny<(Guid?, Guid?, Guid?, Guid?)>(), false), Times.Once);
    library.Verify(l => l.Ensure(cover.ToFileName()), Times.Once);
    covers.Verify(c => c.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_RemovesCoverOnRequest()
  {
    var record = AddRecord("old.jpg");

    await CreateService().Update(new Record(record.RecordId, "Title", string.Empty), [], removeCover: true);

    records.Verify(r => r.Update(It.Is<Record>(u => u.Cover == null), It.IsAny<(Guid?, Guid?, Guid?, Guid?)>(), false), Times.Once);
    covers.Verify(c => c.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_KeepsCoverWithoutChange()
  {
    var record = AddRecord("old.jpg");

    await CreateService().Update(new Record(record.RecordId, "Title", string.Empty), []);

    covers.Verify(c => c.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_DoesNotRemoveCoverOfForeignRecord()
  {
    var record = AddRecord("old.jpg", "beta");

    await CreateService().Update(new Record(record.RecordId, "Title", string.Empty), [], removeCover: true);

    covers.Verify(c => c.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task DeleteRecord_KeepsCoverInTheLibrary()
  {
    var record = AddRecord("old.jpg");

    await CreateService().DeleteRecord(record.RecordId);

    covers.Verify(c => c.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Update_TakesChosenCoverOfTheLibrary()
  {
    var record = AddRecord("old.jpg");

    await CreateService().Update(new Record(record.RecordId, "Title", string.Empty) { Cover = "chosen.jpg" }, []);

    records.Verify(r => r.Update(It.Is<Record>(u => u.Cover == "chosen.jpg"), It.IsAny<(Guid?, Guid?, Guid?, Guid?)>(), false), Times.Once);
  }

  [Theory]
  [InlineData(null, null, "default.jpg")]
  [InlineData("own.jpg", null, "own.jpg")]
  [InlineData(null, "beta", null)]
  public async Task SaveMetaData_AddsDefaultCoverToOwnRecordsWithoutCover(string? cover, string? owner, string? expected)
  {
    library.Setup(l => l.Match("Genre", "Artist", "Album")).Returns("default.jpg");
    var metaData = new RecordMetaData { Genre = "Genre", Artist = "Artist", Album = "Album", Cover = cover, OwnerInstance = owner };

    await CreateService().SaveMetaData(metaData, []);

    Assert.Equal(expected, metaData.Cover);
    library.Verify(l => l.Ensure(It.IsAny<string>()), Times.Exactly(expected == null ? 0 : 1));
  }

  [Theory]
  [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
  [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "image/png")]
  [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38 }, null)]
  [InlineData(new byte[] { }, null)]
  public void ToContentType_DetectsSupportedImages(byte[] data, string? expected)
  {
    Assert.Equal(expected, data.ToContentType());
  }

  [Theory]
  [InlineData("AbCdEfGh-_123456.jpg", true)]
  [InlineData("../../etc/passwd", false)]
  [InlineData("AbCdEfGh-_123456.png", false)]
  public void IsCoverFileName_AcceptsOnlyGeneratedNames(string name, bool expected)
  {
    Assert.Equal(expected, name.IsCoverFileName());
  }
}
