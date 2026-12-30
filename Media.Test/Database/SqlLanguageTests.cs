using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Types.Recordings;
using Media.DBContext;
using Media.Infrastructure.Repositories.Library;
using Media.Infrastructure.Repositories.Recordings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Database;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlLanguageTests : IAsyncLifetime
{
  private const string Migration = "20261226210000_Changed_LanguagesToCodes";
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;
  private SqlRecordsRepository records = null!;
  private SqlLanguageRepository languages = null!;

  private ApplicationDBContext Context() =>
    new(new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql(connection).Options);

  public async ValueTask InitializeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    connection = new NpgsqlConnectionStringBuilder(Server) { Database = $"media_test_{Guid.NewGuid():N}" }.ConnectionString;
    using var context = Context();
    await context.Database.MigrateAsync();
    records = new SqlRecordsRepository(Context, new Mock<IGroupRepository>().Object);
    languages = new SqlLanguageRepository(Context);
  }

  public async ValueTask DisposeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    NpgsqlConnection.ClearAllPools();
    using var context = Context();
    await context.Database.EnsureDeletedAsync();
  }

  private static void RequireDatabase() => Assert.SkipWhen(string.IsNullOrEmpty(Server), "MEDIA_TEST_DATABASE is not set.");

  private async Task<Guid?> Add(string title, string? language, params DBContext.Models.Group[] groups)
  {
    var id = (await languages.TryGetOrCreate(language))?.LanguageId;
    using var context = Context();
    context.AttachRange(groups);
    context.Records.Add(Record(title, id, groups));
    await context.SaveChangesAsync();
    return id;
  }

  private static DBContext.Models.Record Record(string title, Guid? language, params DBContext.Models.Group[] groups) => new()
  {
    RecordId = Guid.NewGuid(),
    Title = title,
    FilePath = $"{title}.mp3",
    Checksum = Guid.NewGuid().ToString("N"),
    Date = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    LanguageId = language,
    Groups = groups,
  };

  private Guid Id(string name) => languages.ListLanguages(null, false, [], 0, 100).Items.Single(l => l.Name == name).LanguageId;

  private List<string> Titles(TagFilter filter) => [.. records.List(null, filter, false, [], 0, 100).Items.Select(r => r.Title!).Order()];

  // follows the links of the player from the first to the last record
  private List<string> Played(TagFilter filter)
  {
    var titles = new List<string>();
    var record = records.Next(Guid.NewGuid(), null, filter, false, [], true, false);
    while (record != null)
    {
      titles.Add(record.Title!);
      record = records.Next(record.RecordId, null, filter, false, [], false, false);
    }

    return titles;
  }

  [Fact]
  public async Task Filter_FindsLanguageInCombinations()
  {
    RequireDatabase();
    await Add("german", "Deutsch");
    var both = await Add("both", "Russian; German");
    await Add("russian", "Russisch");
    await Add("none", null);

    var german = new TagFilter { Languages = [Id("Deutsch")] };
    var notGerman = new TagFilter { Languages = [Id("Deutsch")], Inverted = [FilterNames.Languages] };

    Assert.Equal(["both", "german"], Titles(german));
    Assert.Equal(["both", "german"], Played(german).Order());
    Assert.Equal(["none", "russian"], Titles(notGerman));
    Assert.Equal(["none", "russian"], Played(notGerman).Order());
    Assert.Equal(["both"], Titles(new TagFilter { Languages = [both!.Value] }));
    Assert.Empty(Titles(new TagFilter { Languages = [Guid.NewGuid()] }));
    Assert.Equal("Deutsch/Russisch", records.List(null, new TagFilter { Languages = [both.Value] }, false, [], 0, 1).Items[0].Language);
  }

  [Fact]
  public async Task Next_FollowsInvertedTags()
  {
    RequireDatabase();
    var genre = new DBContext.Models.Genre { GenreId = Guid.NewGuid(), Name = "Speech" };
    var artist = new DBContext.Models.Artist { ArtistId = Guid.NewGuid(), Name = "Choir" };
    var album = new DBContext.Models.Album { AlbumId = Guid.NewGuid(), AlbumName = "Live" };
    using (var context = Context())
    {
      var tagged = Record("tagged", null);
      (tagged.Genre, tagged.Artist, tagged.Album) = (genre, artist, album);
      context.Records.AddRange(tagged, Record("first", null), Record("second", null));
      await context.SaveChangesAsync();
    }

    TagFilter[] filters =
    [
      new() { Genres = [genre.GenreId], Inverted = [FilterNames.Genres] },
      new() { GenreNames = ["speech"], Inverted = [FilterNames.Genres] },
      new() { Artists = [artist.ArtistId], Inverted = [FilterNames.Artists] },
      new() { ArtistNames = ["choir"], Inverted = [FilterNames.Artists] },
      new() { Albums = [album.AlbumId], Inverted = [FilterNames.Albums] },
      new() { AlbumNames = ["live"], Inverted = [FilterNames.Albums] },
    ];

    Assert.All(filters, filter => Assert.Equal(["first", "second"], Played(filter).Order()));
    Assert.Equal(["tagged"], Played(new TagFilter { Genres = [genre.GenreId] }));
  }

  [Fact]
  public async Task Sort_OrdersByNameInListAndPlayer()
  {
    RequireDatabase();
    await Add("armenian", "hy");
    await Add("english", "en");
    await Add("both", "de/ru");
    await Add("german", "de");
    await Add("none", null);
    var filter = new TagFilter { Sort = RecordSort.Language };

    var titles = records.List(null, filter, false, [], 0, 10).Items.Select(r => r.Title!).ToList();

    Assert.Equal(["armenian", "german", "both", "english", "none"], titles);
    Assert.Equal(titles, Played(filter));
  }

  [Fact]
  public async Task ListLanguages_ReturnsSingleLanguagesOfTheGroups()
  {
    RequireDatabase();
    var group = new DBContext.Models.Group { GroupId = Guid.NewGuid(), Name = "Group" };
    using (var context = Context())
    {
      context.Groups.Add(group);
      await context.SaveChangesAsync();
    }

    await Add("both", "Deutsch/Russisch", group);
    await Add("music", "Musik");

    IEnumerable<string> Names(string? filter, bool byGroup) => languages.ListLanguages(filter, byGroup, [group.GroupId], 0, 100).Items.Select(l => l.Name);
    Assert.Equal(["Deutsch", "Musik", "Russisch"], Names(null, false));
    Assert.Equal(["Deutsch", "Russisch"], Names(null, true));
    Assert.Equal(["Russisch"], Names("рус", false));
    Assert.Equal(["Musik"], Names("Instrumental", false));
    Assert.Equal(3, languages.ListLanguages(null, false, [], 1, 1).TotalCount);
    Assert.Equal("Musik", Assert.Single(languages.ListLanguages(null, false, [], 1, 1).Items).Name);
  }

  [Fact]
  public async Task TryRemove_KeepsLanguagesOfUsedCombinations()
  {
    RequireDatabase();
    await Add("both", "Deutsch/Russisch");
    await languages.TryGetOrCreate("Deutsch/Englisch");

    await languages.TryRemove("Deutsch/Englisch");
    await languages.TryRemove("Russisch");

    using var context = Context();
    Assert.Equal(["de", "de/ru", "ru"], context.Languages.Select(l => l.Name).AsEnumerable().Order(StringComparer.Ordinal));
  }

  [Fact]
  public async Task Migration_ConvertsNamesToCodesAndBack()
  {
    RequireDatabase();
    string[] names = ["Deutsch", "German", "немецкий", "Russisch/Deutsch", "German; Russian", "Musik", "Instrumental", "Unbekannt", "Klingon", "English, Klingon", "Weißrussisch", "Українська", "", "Kyrgyz"];
    using var context = Context();
    var migrator = context.GetService<IMigrator>();
    var migrations = context.Database.GetMigrations().ToList();
    await migrator.MigrateAsync(migrations[migrations.IndexOf(Migration) - 1], TestContext.Current.CancellationToken);
    foreach (var name in names)
    {
      var language = new DBContext.Models.Language { LanguageId = Guid.NewGuid(), Name = name };
      context.Languages.Add(language);
      context.Records.Add(Record(name.Length == 0 ? "empty" : name.Replace("/", "|"), language.LanguageId));
      if (name == "German")
      {
        context.Records.Add(Record("second german", language.LanguageId));
      }
    }

    await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    var german = context.Languages.Single(l => l.Name == "German").LanguageId;

    await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);

    using (var migrated = Context())
    {
      var stored = migrated.Records.Include(r => r.Language).ToDictionary(r => r.Title, r => r.Language!.Name);
      Assert.Equal(names.Length + 1, stored.Count);
      Assert.All(names.Where(n => n.Length > 0), n => Assert.Equal(Media.Application.Extensions.RecordLanguageExtensions.ToLanguageCodes(n), stored[n.Replace("/", "|")]));
      Assert.Equal(german, migrated.Languages.Single(l => l.Name == "de").LanguageId);
      var all = migrated.Languages.Select(l => l.Name).ToList();
      Assert.Equal(all.Count, all.Distinct().Count());
      Assert.Contains("ru", all);
      Assert.Contains("en", all);
    }

    await migrator.MigrateAsync(migrations[migrations.IndexOf(Migration) - 1], TestContext.Current.CancellationToken);

    using var reverted = Context();
    var restored = reverted.Records.Include(r => r.Language).ToDictionary(r => r.Title, r => r.Language!.Name);
    Assert.Equal("Deutsch/Russisch", restored["Russisch|Deutsch"]);
    Assert.Equal("Musik", restored["Instrumental"]);
    Assert.Equal("Englisch/Klingon", restored["English, Klingon"]);
  }
}
