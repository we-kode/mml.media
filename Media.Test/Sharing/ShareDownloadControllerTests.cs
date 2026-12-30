using Media.API.Controllers.Recordings;
using Media.API.Controllers.Sharing;
using Media.API.Services.Sharing;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Contracts.Services.Sharing;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Sharing;

public class ShareDownloadControllerTests : IDisposable
{
  private const string Token = "secret-token";
  private readonly Mock<IShareLinkRepository> links = new();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<ICoverLoader> covers = new();
  private readonly Mock<IShareLinkRevoker> revoker = new();
  private readonly string folder = TestEnvironment.CreateTempFolder();
  private readonly MemoryStream body = new();

  public ShareDownloadControllerTests()
  {
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([]);
  }

  public void Dispose()
  {
    Directory.Delete(folder, true);
    GC.SuppressFinalize(this);
  }

  private ShareDownloadController Create()
  {
    return new ShareDownloadController(links.Object, records.Object, new ShareArchiveService(records.Object, covers.Object), revoker.Object, new SharePages(new ShareStyling()), new ShareListening(links.Object))
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Response = { Body = body } } },
    };
  }

  private ShareLink Link(bool singleUse, params Guid[] ids)
  {
    return Link(singleUse, false, ids);
  }

  private ShareLink Link(bool singleUse, bool allowListening, params Guid[] ids)
  {
    var link = new ShareLink { Id = Guid.NewGuid(), SingleUse = singleUse, AllowListening = allowListening, ExpiresAt = DateTime.UtcNow.AddHours(1), RecordIds = ids };
    links.Setup(l => l.Find(ShareTokens.Hash(Token), It.IsAny<DateTime>())).Returns(() => link.ListenGrantHash == null ? link : null);
    links.Setup(l => l.FindForListening(ShareTokens.Hash(Token), It.IsAny<DateTime>())).Returns(link);
    links.Setup(l => l.TryUse(link.Id, It.IsAny<DateTime>())).ReturnsAsync(() => link.ListenGrantHash == null);
    links.Setup(l => l.TryUseForListening(link.Id, It.IsAny<DateTime>(), It.IsAny<string>()))
      .ReturnsAsync(() => link.ListenGrantHash == null)
      .Callback((Guid _, DateTime _, string hash) => link.ListenGrantHash = hash);
    revoker.Setup(r => r.KeepIfAllowed(link, It.IsAny<bool>())).ReturnsAsync(true);
    return link;
  }

  private ShareDownloadController StreamController(string? grant = null, string? range = null)
  {
    var controller = Create();
    controller.HttpContext.RequestServices = new ServiceCollection().AddLogging().AddMvcCore().Services.BuildServiceProvider();
    controller.Request.Method = HttpMethods.Get;
    if (grant != null)
    {
      controller.Request.Headers.Cookie = $"mml_listen_grant={grant}";
    }

    if (range != null)
    {
      controller.Request.Headers.Range = range;
    }

    return controller;
  }

  private static SetCookieHeaderValue? Grant(ShareDownloadController controller)
  {
    return SetCookieHeaderValue.ParseList([.. controller.Response.Headers.SetCookie.OfType<string>()]).SingleOrDefault(c => c.Name == "mml_listen_grant");
  }

  private static async Task<int> Status(IActionResult result, ShareDownloadController controller)
  {
    await result.ExecuteResultAsync(controller.ControllerContext);
    return controller.Response.StatusCode;
  }

  private Media.Application.Models.Recordings.Record AddRecord(string title, string content)
  {
    var record = new Media.Application.Models.Recordings.Record(Guid.NewGuid(), title, "alpha");
    var path = Path.Combine(folder, record.RecordId.ToString("N"));
    File.WriteAllText(path, content);
    records.Setup(r => r.StreamRecord(record.RecordId)).Returns(() => new RecordStream("audio/mpeg", File.OpenRead(path)) { FileName = title });
    return record;
  }

  [Fact]
  public async Task Preview_DoesNotUseUpTheLink()
  {
    Link(true, Guid.NewGuid());

    var result = await Create().Preview(Token);

    Assert.Equal(StatusCodes.Status200OK, result.StatusCode);
    links.Verify(l => l.TryUse(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
  }

  [Fact]
  public async Task Preview_IsGenericAndContainsNoTitles()
  {
    var record = AddRecord("Secret title", "x");
    Link(false, record.RecordId);

    var page = (await Create().Preview(Token)).Content!;

    Assert.DoesNotContain("Secret title", page);
    Assert.Contains("data-n=\"1\"", page);
    records.Verify(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>()), Times.Never);
  }

  [Fact]
  public async Task Preview_UnknownLinkIsGone()
  {
    Assert.Equal(StatusCodes.Status410Gone, (await Create().Preview("unknown")).StatusCode);
  }

  [Fact]
  public async Task RevokedLinkIsGoneAndNotUsed()
  {
    var link = Link(true, Guid.NewGuid());
    revoker.Setup(r => r.KeepIfAllowed(link, It.IsAny<bool>())).ReturnsAsync(false);

    Assert.Equal(StatusCodes.Status410Gone, (await Create().Preview(Token)).StatusCode);
    var download = Assert.IsType<ContentResult>(await Create().Download(Token));
    Assert.Equal(StatusCodes.Status410Gone, download.StatusCode);
    links.Verify(l => l.TryUse(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
  }

  [Fact]
  public async Task Download_ExpiredOrUsedLinkIsGone()
  {
    var link = Link(true, Guid.NewGuid());
    links.Setup(l => l.TryUse(link.Id, It.IsAny<DateTime>())).ReturnsAsync(false);

    var result = await Create().Download(Token);

    var page = Assert.IsType<ContentResult>(result);
    Assert.Equal(StatusCodes.Status410Gone, page.StatusCode);
    Assert.DoesNotContain("secret-token", page.Content);
  }

  [Fact]
  public async Task Download_SingleRecordIsAudioFileNamedByTitle()
  {
    var record = AddRecord("Sermon: part 1", "audio");
    Link(false, record.RecordId);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([record]);

    var result = await Create().Download(Token);

    var file = Assert.IsType<FileStreamResult>(result);
    Assert.Equal("audio/mpeg", file.ContentType);
    Assert.Equal("Sermon part 1.mp3", file.FileDownloadName);
    await file.FileStream.DisposeAsync();
  }

  [Fact]
  public async Task Download_ContainsTheCurrentTags()
  {
    byte[] cover = [0xFF, 0xD8, 0xFF, 1, 2, 3];
    covers.Setup(c => c.Load("cover.jpg")).ReturnsAsync(cover);
    var audio = new string('a', 200_000);
    var record = AddRecord("Größe Привет", audio);
    (record.Artist, record.Album, record.Genre, record.Language, record.TrackNumber, record.Cover) = ("Choir", "Album", "Predigt", "Deutsch", 7, "cover.jpg");
    var other = AddRecord("Other", audio);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns((IEnumerable<Guid> ids) => [.. new[] { record, other }.Where(r => ids.Contains(r.RecordId))]);

    Link(false, record.RecordId);
    var file = Assert.IsType<FileStreamResult>(await Create().Download(Token));
    var single = new MemoryStream();
    await using (file.FileStream)
    {
      await file.FileStream.CopyToAsync(single);
      Assert.Equal(file.FileStream.Length, single.Length);
    }

    Link(false, record.RecordId, other.RecordId);
    await Create().Download(Token);
    body.Position = 0;
    using var archive = new ZipArchive(body);
    var zipped = new MemoryStream();
    await using (var entry = archive.Entries.Single(e => e.FullName != "Other.mp3").Open())
    {
      await entry.CopyToAsync(zipped);
    }

    Assert.Equal(single.ToArray(), zipped.ToArray());
    Assert.EndsWith(audio, System.Text.Encoding.Latin1.GetString(single.ToArray()));
    var tag = new TagLib.Id3v2.Tag(new TagLib.ByteVector(single.ToArray()));
    Assert.Equal(("Größe Привет", "Choir", "Album", "Predigt", 7u, "Deutsch"), (tag.Title, tag.FirstPerformer, tag.Album, tag.FirstGenre, tag.Track, tag.GetTextAsString("TLAN")));
    Assert.Equal(cover, tag.Pictures.Single().Data.Data);
  }

  [Fact]
  public async Task Download_SeveralRecordsAreZippedWithUniqueTitleNames()
  {
    var first = AddRecord("Song", "one");
    var second = AddRecord("Song", "two");
    var third = AddRecord("Other", "three");
    Link(true, first.RecordId, second.RecordId, third.RecordId);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([first, second, third]);

    var controller = Create();
    var result = await controller.Download(Token);

    Assert.IsType<EmptyResult>(result);
    Assert.Contains($"Records_{DateTime.UtcNow:yyyy-MM-dd}.zip", controller.Response.Headers.ContentDisposition.ToString());
    body.Position = 0;
    using var archive = new ZipArchive(body);
    Assert.Equal(["Other.mp3", "Song (2).mp3", "Song.mp3"], archive.Entries.Select(e => e.FullName).Order().ToArray());
  }

  [Fact]
  public async Task Download_SkipsRecordsWithoutFile()
  {
    var existing = AddRecord("Present", "x");
    var missing = new Media.Application.Models.Recordings.Record(Guid.NewGuid(), "Missing", "alpha");
    records.Setup(r => r.StreamRecord(missing.RecordId)).Throws<FileNotFoundException>();
    Link(false, existing.RecordId, missing.RecordId);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([existing, missing]);

    await Create().Download(Token);

    body.Position = 0;
    using var archive = new ZipArchive(body);
    Assert.Equal(["Present.mp3"], archive.Entries.Select(e => e.FullName).ToArray());
  }

  [Fact]
  public async Task Stream_AllowedLinkStreamsTheRecordInlineWithRanges()
  {
    var record = AddRecord("Song", "0123456789");
    Link(true, true, Guid.NewGuid(), record.RecordId);
    var controller = Create();
    controller.HttpContext.RequestServices = new ServiceCollection().AddLogging().AddMvcCore().Services.BuildServiceProvider();
    controller.Request.Method = HttpMethods.Get;
    controller.Request.Headers.Range = "bytes=2-5";

    var result = await controller.Stream(Token, 1);
    await result.ExecuteResultAsync(controller.ControllerContext);

    Assert.Equal(StatusCodes.Status206PartialContent, controller.Response.StatusCode);
    Assert.Equal("audio/mpeg", controller.Response.ContentType);
    Assert.Equal("inline", controller.Response.Headers.ContentDisposition.ToString());
    Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    Assert.Equal("2345", System.Text.Encoding.UTF8.GetString(body.ToArray()));
  }

  [Fact]
  public async Task Stream_DoesNotUseUpMultiUseLinks()
  {
    var record = AddRecord("Song", "audio");
    Link(false, true, record.RecordId);
    var controller = StreamController();

    var file = Assert.IsType<FileStreamResult>(await controller.Stream(Token, 0));

    await file.FileStream.DisposeAsync();
    Assert.True(file.EnableRangeProcessing);
    Assert.Empty(file.FileDownloadName);
    Assert.Null(Grant(controller));
    links.Verify(l => l.TryUse(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
    links.Verify(l => l.TryUseForListening(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
    var download = Assert.IsType<FileStreamResult>(await Create().Download(Token));
    await download.FileStream.DisposeAsync();
  }

  [Fact]
  public async Task Stream_FirstStreamUsesUpSingleUseLinkAndSetsTheListenGrant()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(true, true, record.RecordId);
    var controller = StreamController();

    Assert.Equal(StatusCodes.Status200OK, await Status(await controller.Stream(Token, 0), controller));

    var grant = Grant(controller)!;
    Assert.Equal(ShareTokens.Hash(grant.Value.ToString()), link.ListenGrantHash);
    Assert.True(grant.HttpOnly);
    Assert.True(grant.Secure);
    Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, grant.SameSite);
    Assert.Equal($"/media/s/stream/{Token}", grant.Path.ToString());
    Assert.Equal(link.ExpiresAt, grant.Expires!.Value.UtcDateTime, TimeSpan.FromSeconds(1));
    links.Verify(l => l.TryUseForListening(link.Id, It.IsAny<DateTime>(), link.ListenGrantHash!), Times.Once);
  }

  [Fact]
  public async Task Stream_ListenGrantKeepsPlayingAllRecordsWithRanges()
  {
    var first = AddRecord("Song", "audio");
    var second = AddRecord("Other", "0123456789");
    Link(true, true, first.RecordId, second.RecordId);
    var controller = StreamController();
    await Status(await controller.Stream(Token, 0), controller);
    var grant = Grant(controller)!.Value.ToString();
    body.SetLength(0);

    var seek = StreamController(grant, "bytes=2-5");

    Assert.Equal(StatusCodes.Status206PartialContent, await Status(await seek.Stream(Token, 1), seek));
    Assert.Equal("2345", System.Text.Encoding.UTF8.GetString(body.ToArray()));
    Assert.Null(Grant(seek));
    links.Verify(l => l.TryUseForListening(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task Stream_UsedLinkWithoutValidListenGrantIsGone()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(true, true, record.RecordId);
    var controller = StreamController();
    await Status(await controller.Stream(Token, 0), controller);
    var grant = Grant(controller)!.Value.ToString();

    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController().Stream(Token, 0)).StatusCode);
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController("wrong").Stream(Token, 0)).StatusCode);
    link.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController(grant).Stream(Token, 0)).StatusCode);
  }

  [Fact]
  public async Task Stream_DeletedListeningLinkIsGone()
  {
    var record = AddRecord("Song", "audio");
    Link(true, true, record.RecordId);
    var controller = StreamController();
    await Status(await controller.Stream(Token, 0), controller);
    var grant = Grant(controller)!.Value.ToString();
    links.Setup(l => l.FindForListening(ShareTokens.Hash(Token), It.IsAny<DateTime>())).Returns((ShareLink?)null);

    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController(grant).Stream(Token, 0)).StatusCode);
  }

  [Fact]
  public async Task Download_AfterListeningIsGone()
  {
    var record = AddRecord("Song", "audio");
    Link(true, true, record.RecordId);
    var controller = StreamController();
    await Status(await controller.Stream(Token, 0), controller);

    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ContentResult>(await Create().Download(Token)).StatusCode);
    Assert.Equal(StatusCodes.Status410Gone, (await Create().Preview(Token)).StatusCode);
  }

  [Fact]
  public async Task Stream_OnlyTheRequestWhichUsesTheLinkGetsTheListenGrant()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(true, true, record.RecordId);
    links.Setup(l => l.TryUseForListening(link.Id, It.IsAny<DateTime>(), It.IsAny<string>())).ReturnsAsync(false);
    var controller = StreamController();

    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await controller.Stream(Token, 0)).StatusCode);
    Assert.Null(Grant(controller));
  }

  [Fact]
  public async Task Stream_ChecksRevocationWithCachedGroups()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(false, true, record.RecordId);

    var file = Assert.IsType<FileStreamResult>(await Create().Stream(Token, 0));
    await file.FileStream.DisposeAsync();
    await Create().Preview(Token);

    revoker.Verify(r => r.KeepIfAllowed(link, true), Times.Once);
    revoker.Verify(r => r.KeepIfAllowed(link, false), Times.Once);
  }

  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, -1)]
  [InlineData(true, 1)]
  public async Task Stream_NotAllowedOrOutOfRangeIsNotFound(bool allowListening, int index)
  {
    var record = AddRecord("Song", "audio");
    Link(false, allowListening, record.RecordId);

    Assert.IsType<NotFoundResult>(await Create().Stream(Token, index));
  }

  [Fact]
  public async Task Stream_UnknownExpiredOrRevokedLinkIsGone()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(false, true, record.RecordId);
    revoker.Setup(r => r.KeepIfAllowed(link, It.IsAny<bool>())).ReturnsAsync(false);

    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await Create().Stream(Token, 0)).StatusCode);
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await Create().Stream("unknown", 0)).StatusCode);
    records.Verify(r => r.StreamRecord(It.IsAny<Guid>()), Times.Never);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Preview_ShowsPlayersOnlyIfListeningIsAllowed(bool allowListening)
  {
    Link(true, allowListening, Guid.NewGuid(), Guid.NewGuid());

    var page = (await Create().Preview(Token)).Content!;

    Assert.Equal(allowListening ? 1 : 0, page.Split("<audio ").Length - 1);
    Assert.Equal(allowListening, page.Contains("data-src=\"../stream/secret-token/\""));
    Assert.Contains("<form method=\"post\">", page);
  }

  private static List<string?> TitleList(IActionResult result)
  {
    var value = Assert.IsType<OkObjectResult>(result).Value!;
    return [.. System.Text.Json.JsonSerializer.SerializeToElement(value).EnumerateArray()
      .Select(e => e.ValueKind == System.Text.Json.JsonValueKind.Null ? null : $"{e.GetProperty("title").GetString()}|{e.GetProperty("artist").GetString()}")];
  }

  [Fact]
  public async Task Titles_ReturnsTitlesAndArtistsInTheOrderOfTheLink()
  {
    var first = new Media.Application.Models.Recordings.Record(Guid.NewGuid(), "First", "alpha") { Artist = "Artist" };
    var second = new Media.Application.Models.Recordings.Record(Guid.NewGuid(), "Second", "alpha");
    Link(false, true, second.RecordId, Guid.NewGuid(), first.RecordId);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([first, second]);
    var controller = StreamController();

    var titles = TitleList(await controller.Titles(Token));

    Assert.Equal(["Second|", null, "First|Artist"], titles);
    Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    Assert.Null(Grant(controller));
    links.Verify(l => l.TryUseForListening(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Titles_UseUpSingleUseLinkAndTheGrantKeepsPlaying()
  {
    var record = AddRecord("Song", "audio");
    var link = Link(true, true, record.RecordId);
    records.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>())).Returns([record]);
    var controller = StreamController();

    Assert.Equal(["Song|"], TitleList(await controller.Titles(Token)));

    var grant = Grant(controller)!;
    Assert.Equal(ShareTokens.Hash(grant.Value.ToString()), link.ListenGrantHash);
    Assert.Equal($"/media/s/stream/{Token}", grant.Path.ToString());
    var stream = StreamController(grant.Value.ToString());
    Assert.Equal(StatusCodes.Status200OK, await Status(await stream.Stream(Token, 0), stream));
    Assert.Equal(["Song|"], TitleList(await StreamController(grant.Value.ToString()).Titles(Token)));
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController().Titles(Token)).StatusCode);
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ContentResult>(await Create().Download(Token)).StatusCode);
    links.Verify(l => l.TryUseForListening(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task Titles_NotAllowedIsNotFoundAndUnknownOrRevokedIsGone()
  {
    var link = Link(true, false, Guid.NewGuid());

    Assert.IsType<NotFoundResult>(await StreamController().Titles(Token));
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController().Titles("unknown")).StatusCode);
    revoker.Setup(r => r.KeepIfAllowed(link, true)).ReturnsAsync(false);
    link.AllowListening = true;
    Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<StatusCodeResult>(await StreamController().Titles(Token)).StatusCode);
    links.Verify(l => l.TryUseForListening(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
    records.Verify(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>()), Times.Never);
  }
}
