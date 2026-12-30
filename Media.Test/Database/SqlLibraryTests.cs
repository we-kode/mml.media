using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Models.Sharing;
using Media.Application.Types.Ai;
using Media.Application.Types.Federation;
using Media.Application.Types.Library;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Library;
using Media.Infrastructure.Repositories.Recordings;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Album = Media.DBContext.Models.Album;
using Artist = Media.DBContext.Models.Artist;
using Cover = Media.DBContext.Models.Cover;
using Genre = Media.DBContext.Models.Genre;
using ShareRule = Media.DBContext.Models.ShareRule;

namespace Media.Test.Database;

public sealed class SqlLibraryTests : LibraryDatabase
{
  private const string Validation = "{\"validateGenre\":\"required\",\"genres\":\"Predgt, Lied\",\"albums\":\"2024\"}";

  private Task AddValidation() => Add(new Setting { Key = UploadValidation.SettingKey, Value = Validation });

  private LibraryEntry Entry(LibraryType type, Guid id) => Assert.Single(Library.Get(type, [id]));

  [Fact]
  public async Task Entries_CountEveryUsage()
  {
    RequireDatabase();
    await AddValidation();
    var genre = await Add(new Genre { Name = "predgt ", Bitrate = 64 });
    var album = await Add(new Album { AlbumName = "2024" });
    var artist = await Add(new Artist { Name = "Choir", CreatedAt = DateTime.UtcNow });
    var unused = await Add(new Genre { Name = "Unused" });
    await AddRecord(genre, artist, album);
    await Add(new ShareRule { Genres = [genre], Artists = [artist] });
    await Add(new FederationRule { Genres = [genre], Albums = [album], CreatedAt = DateTime.UtcNow });
    await Add(new Cover { FileName = "a", CreatedAt = DateTime.UtcNow, Genres = [genre] });
    await Add(new AiGenreSetting { GenreId = genre.GenreId, Transcribe = true });
    await Add(new AiGenreSetting { GenreId = unused.GenreId });

    var entry = Entry(LibraryType.Genres, genre.GenreId);
    Assert.Equal((1, 1, 1, 1, true, 64, true, false), (entry.Records, entry.ShareRules, entry.SyncRules, entry.Covers, entry.Ai, entry.Bitrate, entry.UploadValidation, entry.IsDeletable));
    entry = Entry(LibraryType.Artists, artist.ArtistId);
    Assert.Equal((1, 1, 0, 0), (entry.Records, entry.ShareRules, entry.SyncRules, entry.Covers));
    entry = Entry(LibraryType.Albums, album.AlbumId);
    Assert.Equal((1, 0, 1, true), (entry.Records, entry.ShareRules, entry.SyncRules, entry.UploadValidation));

    Assert.Equal(2, Library.List(LibraryType.Genres, null, false, 0, 10).TotalCount);
    var free = Assert.Single(Library.List(LibraryType.Genres, "us", true, 0, 10).Items);
    Assert.Equal((unused.GenreId, true), (free.Id, free.IsDeletable));
  }

  [Theory]
  [InlineData(LibraryType.Genres)]
  [InlineData(LibraryType.Artists)]
  [InlineData(LibraryType.Albums)]
  public async Task Create_AddsEveryNameOnce(LibraryType type)
  {
    RequireDatabase();

    Assert.Equal(LibraryStatus.Saved, (await Service.Create(type, " New ")).Status);
    var result = await Service.Create(type, "new");

    var entry = Assert.Single(Library.List(type, null, true, 0, 10).Items);
    Assert.Equal(("New", true), (entry.Name, entry.IsDeletable));
    Assert.Equal(LibraryStatus.Conflict, result.Status);
    Assert.Equal(entry.Id, Assert.Single(result.Conflicts).Id);
  }

  [Fact]
  public async Task Rename_OffersTheEntryWithTheSameName()
  {
    RequireDatabase();
    var typo = await Add(new Genre { Name = "Predgt" });
    var genre = await Add(new Genre { Name = "Predigt" });

    var result = await Service.Rename(LibraryType.Genres, typo.GenreId, " PREDIGT ");

    Assert.Equal(LibraryStatus.Conflict, result.Status);
    Assert.Equal(genre.GenreId, Assert.Single(result.Conflicts).Id);
    Assert.Equal("Predgt", Entry(LibraryType.Genres, typo.GenreId).Name);
    Assert.Equal(LibraryStatus.NotFound, (await Service.Rename(LibraryType.Genres, Guid.NewGuid(), "New")).Status);
    Assert.Equal(LibraryStatus.Saved, (await Service.Rename(LibraryType.Genres, genre.GenreId, "predigt")).Status);
    Assert.Equal("predigt", Entry(LibraryType.Genres, genre.GenreId).Name);
  }

  [Fact]
  public async Task Rename_UpdatesValidationAndPartners()
  {
    RequireDatabase();
    await AddValidation();
    var genre = await Add(new Genre { Name = "Predgt" });
    var peer = await AddPeer();
    await AddLink(peer, await AddRecord(genre));
    await AddLink(peer, await AddRecord());
    await AddRecord(genre, owner: "beta");

    Assert.Equal(LibraryStatus.Saved, (await Service.Rename(LibraryType.Genres, genre.GenreId, " Predigt ")).Status);
    Assert.Equal(LibraryStatus.Saved, (await Service.Rename(LibraryType.Genres, genre.GenreId, "Sermon")).Status);

    using var context = Context();
    Assert.Equal(["Sermon", "Lied"], UploadValidation.Parse(context.Settings.Single(s => s.Key == UploadValidation.SettingKey).Value).AcceptedNames(LibraryType.Genres));
    Assert.Equal((int)FederationJobType.UpdateRecord, Assert.Single(context.FederationJobs.ToList()).Type);
    VerifyAnnounced(1);
  }

  [Fact]
  public async Task Merge_ReplacesEveryUsage()
  {
    RequireDatabase();
    await AddValidation();
    var typo = await Add(new Genre { Name = "Predgt", Bitrate = 64 });
    var genre = await Add(new Genre { Name = "Predigt" });
    var record = await AddRecord(typo);
    var received = await AddRecord(typo, owner: "beta");
    var both = await Add(new ShareRule { Genres = [typo, genre] });
    var onlyTypo = await Add(new ShareRule { Genres = [typo] });
    var sync = await Add(new FederationRule { Genres = [typo], CreatedAt = DateTime.UtcNow });
    var cover = await Add(new Cover { FileName = "a", CreatedAt = DateTime.UtcNow, Genres = [typo] });
    await Add(new AiGenreSetting { GenreId = typo.GenreId, Transcribe = true });
    await Add(new AiGenreSetting { GenreId = genre.GenreId });
    await Add(new ShareQuery { Token = "t", QueryHash = "h", Query = $"{{\"Genre\":[\"{typo.GenreId}\"]}}" });

    Assert.Equal(LibraryStatus.Saved, (await Service.Merge(LibraryType.Genres, typo.GenreId, genre.GenreId)).Status);

    using var context = Context();
    Guid[] expected = [genre.GenreId];
    Assert.Equal(expected, context.Genres.Select(g => g.GenreId));
    Assert.All(context.Records.ToList(), r => Assert.Equal(genre.GenreId, r.GenreId));
    Assert.Equal(expected, context.ShareRules.Where(r => r.ShareRuleId == both.ShareRuleId).SelectMany(r => r.Genres).Select(g => g.GenreId));
    Assert.Equal(expected, context.ShareRules.Where(r => r.ShareRuleId == onlyTypo.ShareRuleId).SelectMany(r => r.Genres).Select(g => g.GenreId));
    Assert.Equal(expected, context.FederationRules.Where(r => r.RuleId == sync.RuleId).SelectMany(r => r.Genres).Select(g => g.GenreId));
    Assert.Equal(expected, context.Covers.Where(c => c.CoverId == cover.CoverId).SelectMany(c => c.Genres).Select(g => g.GenreId));
    Assert.True(Assert.Single(context.AiGenreSettings.ToList()).Transcribe);
    Assert.Equal(64, context.Genres.Single().Bitrate);
    Assert.Contains(genre.GenreId.ToString(), context.ShareQueries.Single().Query);
    Assert.Equal(["Predigt", "Lied"], UploadValidation.Parse(context.Settings.Single(s => s.Key == UploadValidation.SettingKey).Value).AcceptedNames(LibraryType.Genres));
  }

  [Theory]
  [InlineData(LibraryType.Artists)]
  [InlineData(LibraryType.Albums)]
  public async Task Merge_WorksForArtistsAndAlbums(LibraryType type)
  {
    RequireDatabase();
    var artists = new[] { await Add(new Artist { Name = "A", CreatedAt = DateTime.UtcNow }), await Add(new Artist { Name = "B", CreatedAt = DateTime.UtcNow }) };
    var albums = new[] { await Add(new Album { AlbumName = "A" }), await Add(new Album { AlbumName = "B" }) };
    await AddRecord(null, artists[0], albums[0]);
    await Add(new ShareRule { Artists = [artists[0]], Albums = [albums[0]] });
    var (id, target) = type == LibraryType.Artists ? (artists[0].ArtistId, artists[1].ArtistId) : (albums[0].AlbumId, albums[1].AlbumId);

    Assert.Equal(LibraryStatus.Saved, (await Service.Merge(type, id, target)).Status);

    var entry = Entry(type, target);
    Assert.Equal((1, 1), (entry.Records, entry.ShareRules));
    Assert.Empty(Library.Get(type, [id]));
    Assert.Equal(LibraryStatus.NotFound, (await Service.Merge(type, target, target)).Status);
  }

  [Fact]
  public async Task AiSetting_WithoutTranscriptionAndPromptIsNoUsageAndIsReplacedByMerge()
  {
    RequireDatabase();
    var source = await Add(new Genre { Name = "A" });
    var target = await Add(new Genre { Name = "B" });
    await Add(new AiGenreSetting { GenreId = source.GenreId, Transcribe = true, TitleMode = (int)AiTitleMode.Beginning });
    await Add(new AiGenreSetting { GenreId = target.GenreId, TitleMode = (int)AiTitleMode.Content });
    Assert.True(Entry(LibraryType.Genres, source.GenreId).Ai);
    Assert.False(Entry(LibraryType.Genres, target.GenreId).Ai);

    await Service.Merge(LibraryType.Genres, source.GenreId, target.GenreId);

    using var context = Context();
    Assert.True(Assert.Single(context.AiGenreSettings.ToList()).Transcribe);
  }

  [Fact]
  public async Task Merge_KeepsSettingsOfTheTarget()
  {
    RequireDatabase();
    var source = await Add(new Genre { Name = "A", Bitrate = 64 });
    var target = await Add(new Genre { Name = "B", Bitrate = 128 });
    await Add(new AiGenreSetting { GenreId = source.GenreId, Transcribe = true });
    await Add(new AiGenreSetting { GenreId = target.GenreId, CustomPrompt = "Verses" });

    await Service.Merge(LibraryType.Genres, source.GenreId, target.GenreId);

    using var context = Context();
    Assert.Equal(128, context.Genres.Single().Bitrate);
    var setting = Assert.Single(context.AiGenreSettings.ToList());
    Assert.Equal((false, "Verses"), (setting.Transcribe, setting.CustomPrompt));
  }

  [Fact]
  public async Task Delete_KeepsAllEntriesIfOneIsUsed()
  {
    RequireDatabase();
    var used = await Add(new Genre { Name = "Used" });
    var unused = await Add(new Genre { Name = "Unused" });
    await Add(new FederationRule { Genres = [used], CreatedAt = DateTime.UtcNow });

    var result = await Service.Delete(LibraryType.Genres, [used.GenreId, unused.GenreId]);

    Assert.Equal(LibraryStatus.Conflict, result.Status);
    Assert.Equal(used.GenreId, Assert.Single(result.Conflicts).Id);
    Assert.Equal(2, Library.List(LibraryType.Genres, null, false, 0, 10).TotalCount);
    Assert.Equal(LibraryStatus.Saved, (await Service.Delete(LibraryType.Genres, [unused.GenreId])).Status);
    Assert.Equal(1, Library.List(LibraryType.Genres, null, false, 0, 10).TotalCount);
  }

  [Fact]
  public async Task Delete_WaitsForARuleWhichIsSavedMeanwhile()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Genre" });
    Task<LibraryResult<LibraryEntry>> delete;
    using (var context = Context())
    {
      await using var transaction = await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
      context.Attach(genre);
      context.FederationRules.Add(new FederationRule { Genres = [genre], CreatedAt = DateTime.UtcNow });
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
      delete = Task.Run(() => Service.Delete(LibraryType.Genres, [genre.GenreId]), TestContext.Current.CancellationToken);
      await Task.Delay(500, TestContext.Current.CancellationToken);
      Assert.False(delete.IsCompleted);
      await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    Assert.Equal(LibraryStatus.Conflict, (await delete).Status);
  }

  [Fact]
  public async Task GetOrCreate_FindsNamesWrittenDifferently()
  {
    RequireDatabase();
    var genre = await Add(new Genre { Name = "Predigt" });
    var genres = new SqlGenreRepository(Context);

    Assert.Equal(genre.GenreId, (await genres.TryGetOrCreate(" predigt"))!.GenreId);
    Assert.NotEqual(genre.GenreId, (await genres.TryGetOrCreate(" Lied "))!.GenreId);
    Assert.Null(await genres.TryGetOrCreate(" "));
    using var context = Context();
    Assert.Equal(["Lied", "Predigt"], context.Genres.OrderBy(g => g.Name).Select(g => g.Name));
  }

  [Fact]
  public async Task UpdateBitrates_MovesTheBitrateToTheChosenGenre()
  {
    RequireDatabase();
    var a = await Add(new Genre { Name = "A", Bitrate = 64 });
    var b = await Add(new Genre { Name = "B", Bitrate = 128 });
    var genres = new SqlGenreRepository(Context);

    await genres.UpdateBitrates([new GenreBitrate { GenreId = a.GenreId, Name = "C", Bitrate = 64 }, new GenreBitrate { GenreId = b.GenreId, Name = "A", Bitrate = 128 }]);

    Assert.Equal([("A", 128), ("C", 64)], genres.Bitrates().Items.Select(g => (g.Name, g.Bitrate!.Value)));
  }

  [Theory]
  [InlineData(0, 3, 3)]
  [InlineData(10, 3, 0)]
  public async Task RecordUpdate_MovesTheRecordWithinItsDay(int minutesAfterMidnight, int newTrack, int movedBy)
  {
    RequireDatabase();
    var date = new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Local).ToUniversalTime().AddMinutes(minutesAfterMidnight);
    var record = await AddRecord();
    using (var context = Context())
    {
      await context.Records.ExecuteUpdateAsync(s => s.SetProperty(r => r.Date, date), TestContext.Current.CancellationToken);
    }

    var records = new SqlRecordsRepository(Context, Moq.Mock.Of<Application.Contracts.Repositories.ClientAccess.IGroupRepository>());
    await records.Update(new Application.Models.Recordings.Record(record.RecordId, "Title", string.Empty) { TrackNumber = newTrack }, (null, null, null, null));

    var updated = records.GetRecord(record.RecordId);
    Assert.Equal((newTrack, date.AddMinutes(movedBy)), (updated.TrackNumber, updated.Date));
  }
}
