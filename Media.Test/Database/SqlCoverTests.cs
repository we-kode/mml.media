using Media.Application.Contracts.IO;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Federation;
using Media.Infrastructure.Services.Library;
using Moq;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Album = Media.DBContext.Models.Album;
using Artist = Media.DBContext.Models.Artist;
using Cover = Media.DBContext.Models.Cover;
using Genre = Media.DBContext.Models.Genre;

namespace Media.Test.Database;

public sealed class SqlCoverTests : LibraryDatabase
{
  private static readonly CoverChange Empty = new(null, [], [], []);
  private readonly Mock<ICoverLoader> files = new();

  private CoverService CoverService => new(Covers, files.Object, new SqlFederationJobRepository(Context), Audit.Object);

  private static byte[] Image(byte value) => [0xFF, 0xD8, 0xFF, value];

  private Task<Cover> AddCover(string file, Genre[]? genres = null, Artist[]? artists = null, Album[]? albums = null) =>
    Add(new Cover { FileName = file, CreatedAt = DateTime.UtcNow, Genres = genres ?? [], Artists = artists ?? [], Albums = albums ?? [] });

  [Fact]
  public async Task Match_CombinesValuesWithOrAndCriteriaWithAnd()
  {
    RequireDatabase();
    var sermon = await Add(new Genre { Name = "Sermon" });
    var song = await Add(new Genre { Name = "Song" });
    var choir = await Add(new Artist { Name = "Choir", CreatedAt = DateTime.UtcNow });
    await AddCover("none.jpg");
    await AddCover("genres.jpg", [sermon, song]);
    await AddCover("choir.jpg", [song], [choir]);

    Assert.Equal("genres.jpg", Covers.Match("sermon ", "Choir", null));
    Assert.Equal("choir.jpg", Covers.Match("Song", "CHOIR", "Any"));
    Assert.Equal("genres.jpg", Covers.Match("Song", null, null));
    Assert.Null(Covers.Match("Other", "Choir", null));
    Assert.Null(Covers.Match(null, null, null));
  }

  [Fact]
  public async Task Import_AddsCoversOfRecordsOnce()
  {
    RequireDatabase();
    var file = Image(1).ToFileName();
    await AddRecord(cover: file);
    await AddRecord(cover: file);
    await AddRecord(cover: new string('A', 10000));

    await Covers.Import();
    await Covers.Import();

    var cover = Assert.Single(Covers.List(null, false, null, 0, 10).Items);
    Assert.Equal((file, 2, "Title", false), (cover.FileName, cover.Records, cover.Description, cover.IsDeletable));
  }

  [Fact]
  public async Task List_FiltersByUsageNameAndReference()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Sermon" });
    var artist = await Add(new Artist { Name = "Choir", CreatedAt = DateTime.UtcNow });
    await AddCover("free.jpg");
    var rule = await AddCover("rule.jpg", [genre]);
    await AddCover("used.jpg");
    await AddRecord(artist: artist, cover: "used.jpg");

    Assert.Equal("free.jpg", Assert.Single(Covers.List(null, true, null, 0, 10).Items).FileName);
    Assert.Equal("used.jpg", Assert.Single(Covers.List("choi", false, null, 0, 10).Items).FileName);
    Assert.Equal(rule.CoverId, Assert.Single(Covers.List(null, false, new LibraryReference { Genre = genre.GenreId }, 0, 10).Items).CoverId);
    Assert.Equal(3, Covers.List(null, false, new LibraryReference(), 0, 10).TotalCount);
  }

  [Fact]
  public async Task Create_OffersTheCoverWithTheSameImage()
  {
    RequireDatabase();

    Assert.Equal(LibraryStatus.Saved, (await CoverService.Create(Image(1), Empty with { Name = " Choir " })).Status);
    var result = await CoverService.Create(Image(1), Empty);

    Assert.Equal(LibraryStatus.Conflict, result.Status);
    Assert.Equal("Choir", Assert.Single(result.Conflicts).Name);
    files.Verify(f => f.Save(It.IsAny<byte[]>(), Image(1).ToFileName()), Times.Once);
  }

  [Fact]
  public async Task Update_ReplacesTheImageOfAllRecords()
  {
    RequireDatabase();
    var old = Image(1).ToFileName();
    var cover = await AddCover(old);
    var other = await AddCover(Image(3).ToFileName());
    var peer = await AddPeer();
    await AddLink(peer, await AddRecord(cover: old));
    await AddRecord(cover: old, owner: "beta");

    Assert.Equal(LibraryStatus.Saved, (await CoverService.Update(cover.CoverId, Image(2), Empty)).Status);

    using var context = Context();
    Assert.All(context.Records.ToList(), r => Assert.Equal(Image(2).ToFileName(), r.Cover));
    Assert.Single(context.FederationJobs.ToList());
    files.Verify(f => f.Delete(old), Times.Once);

    var result = await CoverService.Update(cover.CoverId, Image(3), Empty);
    Assert.Equal(other.CoverId, Assert.Single(result.Conflicts).CoverId);
    Assert.Equal(LibraryStatus.NotFound, (await CoverService.Update(Guid.NewGuid(), [], Empty)).Status);
  }

  [Fact]
  public async Task Merge_MovesRecordsAndCriteria()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Sermon" });
    var source = await AddCover("a.jpg", [genre]);
    var target = await AddCover("b.jpg");
    await AddRecord(cover: "a.jpg");

    Assert.Equal(LibraryStatus.Saved, (await CoverService.Merge(source.CoverId, target.CoverId)).Status);

    var cover = Assert.Single(Covers.List(null, false, null, 0, 10).Items);
    Assert.Equal((target.CoverId, 1, 1), (cover.CoverId, cover.Records, cover.Genres.Count));
    files.Verify(f => f.Delete("a.jpg"), Times.Once);
  }

  [Fact]
  public async Task Delete_KeepsUsedAndDefaultCovers()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Sermon" });
    var rule = await AddCover("rule.jpg", [genre]);
    var used = await AddCover("used.jpg");
    var free = await AddCover("free.jpg");
    await AddRecord(cover: "used.jpg");

    Assert.Equal(2, (await CoverService.Delete([rule.CoverId, used.CoverId, free.CoverId])).Conflicts.Count);
    files.Verify(f => f.Delete(It.IsAny<string>()), Times.Never);

    Assert.Equal(LibraryStatus.Saved, (await CoverService.Delete([free.CoverId])).Status);
    files.Verify(f => f.Delete("free.jpg"), Times.Once);
  }
}
