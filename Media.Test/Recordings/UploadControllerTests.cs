using Media.API.Controllers.Recordings;
using Media.API.Services.ClientAccess;
using Media.Application.Constants.Recordings;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Infrastructure.Services.Recordings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Recordings;

public class UploadControllerTests
{
  private const string Tags = """{"title":"Title","genre":"Song","trackNumber":3,"date":"2026-12-28"}""";
  private static readonly byte[] jpeg = [0xFF, 0xD8, 0xFF, 1];
  private readonly Mock<IIndexService> index = new();
  private readonly Mock<IAudioInspector> inspector = new();
  private readonly Mock<IAudioConverter> converter = new();
  private readonly Mock<IRecordValidator> validator = new();
  private readonly Mock<IBackupService> backup = new();
  private readonly Mock<ILogger<UploadController>> logger = new();
  private string? indexed;
  private bool existed;

  private UploadController Create(HttpContext context) => new(
    new UploadService(index.Object, inspector.Object, converter.Object, validator.Object, backup.Object, NullLogger<UploadService>.Instance),
    validator.Object, Mock.Of<IGroupRepository>(), new Mock<IAuthorizationClient>().GrantAll().Object, new ConfigurationBuilder().Build(), logger.Object)
  {
    ControllerContext = new ControllerContext { HttpContext = context },
  };

  private async Task<IActionResult> Upload(string name, string? tags = null, byte[]? cover = null, string? backupRequest = null)
  {
    index.Setup(i => i.IndexFile(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<List<Guid>>(), It.IsAny<UploadTags?>(), It.IsAny<UploadBackup?>()))
      .Callback((string file, DateTime _, List<Guid> _, UploadTags? _, UploadBackup? _) => (indexed, existed) = (file, File.Exists(Path.Combine("/tmp/records", file))))
      .Returns(Task.CompletedTask);
    var files = new FormFileCollection { new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "file", name) };
    if (cover != null)
    {
      files.Add(new FormFile(new MemoryStream(cover), 0, cover.Length, "Cover", "cover.jpg"));
    }

    var fields = new Dictionary<string, StringValues> { ["LastModifiedDate"] = "2024-01-01" };
    if (tags != null)
    {
      fields["Tags"] = tags;
    }

    if (backupRequest != null)
    {
      fields["Backup"] = backupRequest;
    }

    var context = TestEnvironment.AdminContext();
    context.Request.Form = new FormCollection(fields, files);
    return await Create(context).Post();
  }

  private void Readable() => converter.Setup(c => c.Probe(It.IsAny<string>(), It.IsAny<CancellationToken>()))
    .ReturnsAsync(new AudioProbe("pcm_s16le", TimeSpan.FromSeconds(1), 1411, new Dictionary<string, string>()));

  [Theory]
  [InlineData(RecordErrors.Genre)]
  [InlineData(null)]
  public async Task Upload_RejectsInvalidFilesAndLeavesNoFile(string? error)
  {
    inspector.Setup(i => i.IsMp3(It.IsAny<Stream>())).Returns(true);
    validator.Setup(v => v.ValidateFile(It.IsAny<string>(), null)).Returns(error);

    var result = await Upload("a.mp3");

    Assert.Equal(error, (result as BadRequestObjectResult)?.Value);
    Assert.Equal(error == null, existed);
    Assert.False(indexed != null && Directory.Exists(Path.GetDirectoryName(Path.Combine("/tmp/records", indexed))));
  }

  [Fact]
  public async Task Upload_KeepsFilesWithTheSameNameApart()
  {
    Readable();

    Assert.IsType<OkResult>(await Upload("a.wav"));
    var first = indexed;
    Assert.IsType<OkResult>(await Upload("a.wav"));

    Assert.NotEqual(first, indexed);
    Assert.Equal("a.wav", Path.GetFileName(indexed));
  }

  [Theory]
  [InlineData("a.wma", true)]
  [InlineData("a.wav", false)]
  public async Task Upload_RejectsUnsupportedAndUnreadableFiles(string name, bool readable)
  {
    if (readable)
    {
      Readable();
    }

    Assert.Equal(RecordErrors.Format, Assert.IsType<BadRequestObjectResult>(await Upload(name)).Value);
    Assert.Null(indexed);
  }

  [Fact]
  public async Task Upload_PassesTheEnteredTagsAndTheCover()
  {
    Readable();

    Assert.IsType<OkResult>(await Upload("a.wav", Tags, jpeg));

    validator.Verify(v => v.ValidateUpload(new RecordTags("Title", null, null, "Song", null, 3, true)));
    validator.Verify(v => v.ValidateFile(It.IsAny<string>(), It.IsAny<AudioProbe?>()), Times.Never);
    index.Verify(i => i.IndexFile(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<List<Guid>>(),
      It.Is<UploadTags>(t => t.Title == "Title" && t.TrackNumber == 3 && t.Date == new DateOnly(2026, 12, 28) && t.Cover!.Length == jpeg.Length), null));
  }

  [Theory]
  [InlineData(true, """{"session":2,"sessionName":"Evening"}""", true)]
  [InlineData(true, "{}", true)]
  [InlineData(true, null, false)]
  [InlineData(false, """{"session":2}""", false)]
  public async Task Upload_RequestsTheBackupOnlyWithConnectedFolder(bool connected, string? request, bool expected)
  {
    Readable();
    backup.Setup(b => b.ConnectedDrive).Returns(connected ? "cifs" : null);

    Assert.IsType<OkResult>(await Upload("a.wav", Tags, backupRequest: request));

    index.Verify(i => i.IndexFile(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<List<Guid>>(), It.IsAny<UploadTags?>(),
      expected ? UploadBackup.Parse(request!) : null), Times.Once);
  }

  [Theory]
  [InlineData("no json")]
  [InlineData("""{"session":0}""")]
  public async Task Upload_RejectsInvalidBackupRequests(string request)
  {
    Readable();

    Assert.Equal(RecordErrors.InvalidTags, Assert.IsType<BadRequestObjectResult>(await Upload("a.wav", Tags, backupRequest: request)).Value);
    Assert.Null(indexed);
  }

  [Theory]
  [InlineData("no json", "INVALID_TAGS")]
  [InlineData("null", "INVALID_TAGS")]
  [InlineData("""{"trackNumber":-1,"date":"2026-12-28"}""", "INVALID_TAGS")]
  [InlineData("""{"trackNumber":1}""", "INVALID_TAGS")]
  [InlineData(Tags, RecordErrors.Cover)]
  public async Task Upload_RejectsInvalidTagsAndCovers(string tags, string error)
  {
    Readable();

    Assert.Equal(error, Assert.IsType<BadRequestObjectResult>(await Upload("a.wav", tags, [1, 2, 3, 4])).Value);
    Assert.Null(indexed);
  }

  [Fact]
  public async Task Upload_LogsUnexpectedErrors()
  {
    Readable();
    var error = new IOException("No space left on device");
    index.Setup(i => i.IsIndexed(It.IsAny<string>())).Throws(error);

    Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<StatusCodeResult>(await Upload("a.wav", Tags)).StatusCode);

    logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), error, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
  }

  [Fact]
  public async Task Upload_ReportsKnownFilesOnlyWithTags()
  {
    Readable();
    index.Setup(i => i.IsIndexed(It.IsAny<string>())).Returns(true);

    Assert.IsType<ConflictResult>(await Upload("a.wav", Tags));
    Assert.Null(indexed);
    Assert.IsType<OkResult>(await Upload("a.wav"));
  }
}
