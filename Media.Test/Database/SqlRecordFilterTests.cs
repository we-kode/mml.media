using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Recordings;
using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Record = Media.DBContext.Models.Record;
using TagFilter = Media.Application.Contracts.Repositories.Recordings.TagFilter;

namespace Media.Test.Database;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlRecordFilterTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private readonly Guid first = Guid.NewGuid();
  private readonly Guid second = Guid.NewGuid();
  private readonly Guid rock = Guid.NewGuid();
  private readonly Guid jazz = Guid.NewGuid();
  private readonly Guid singer = Guid.NewGuid();
  private string connection = string.Empty;
  private SqlRecordsRepository repository = null!;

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
    var firstGroup = new Group { GroupId = first, Name = "First" };
    var secondGroup = new Group { GroupId = second, Name = "Second" };
    var rockGenre = new Genre { GenreId = rock, Name = "Rock" };
    var jazzGenre = new Genre { GenreId = jazz, Name = "Jazz" };
    var artist = new Artist { ArtistId = singer, Name = "Singer" };
    context.Records.AddRange(
      Record("only first", rockGenre, null, firstGroup),
      Record("both", jazzGenre, artist, firstGroup, secondGroup),
      Record("only second", null, artist, secondGroup));
    await context.SaveChangesAsync();
    repository = new SqlRecordsRepository(Context, new Mock<IGroupRepository>().Object);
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

  private static Record Record(string title, Genre? genre, Artist? artist, params Group[] groups) => new()
  {
    RecordId = Guid.NewGuid(),
    Title = title,
    FilePath = $"{title}.mp3",
    Checksum = Guid.NewGuid().ToString("N"),
    Date = DateTime.UtcNow,
    Genre = genre,
    Artist = artist,
    Groups = groups,
  };

  private IEnumerable<string> Titles(TagFilter filter, bool filterByGroups = true) =>
    repository.List(null, filter, filterByGroups, [first, second], 0, 100).Items.Select(r => r.Title!).Order();

  [Fact]
  public void ExcludedGroups_HideRecordsOnlyInHiddenGroups()
  {
    RequireDatabase();

    Assert.Equal(["both", "only second"], Titles(new TagFilter { ExcludedGroups = [first] }));
  }

  [Fact]
  public void ExcludedGroups_AreSkippedByThePlayer()
  {
    RequireDatabase();
    var filter = new TagFilter { ExcludedGroups = [first] };
    var visible = repository.List(null, filter, true, [first, second], 0, 100).Items;

    var next = repository.Next(visible[0].RecordId, null, filter, true, [first, second], false, false);
    var previous = repository.Previous(visible[1].RecordId, null, filter, true, [first, second], false);
    var upcoming = repository.Upcoming(visible[0].RecordId, null, filter, true, [first, second], true, 10);

    Assert.Equal(visible[1].RecordId, next!.RecordId);
    Assert.Null(repository.Next(next.RecordId, null, filter, true, [first, second], false, false));
    Assert.Equal(visible[0].RecordId, previous!.RecordId);
    Assert.Equal([visible[1].RecordId], upcoming.Select(r => r.RecordId));
    Assert.Equal(2, repository.Upcoming(visible[0].RecordId, null, new TagFilter(), true, [first, second], true, 10).Count);
  }

  [Fact]
  public void Next_ReturnsNothingWithoutVisibleGroups()
  {
    RequireDatabase();

    Assert.Null(repository.Next(Guid.NewGuid(), null, new TagFilter { ExcludedGroups = [first, second] }, true, [first, second], true, false));
    Assert.Null(repository.Next(Guid.NewGuid(), null, new TagFilter(), true, [], true, false));
  }

  [Fact]
  public void Shuffle_ReachesEveryRecord()
  {
    RequireDatabase();
    var visible = repository.List(null, new TagFilter(), true, [first, second], 0, 100).Items.Select(r => r.RecordId).ToHashSet();

    var played = Enumerable.Range(0, 100)
      .Select(_ => repository.Next(Guid.NewGuid(), null, new TagFilter(), true, [first, second], false, true)!.RecordId)
      .ToHashSet();

    Assert.Equal(3, visible.Count);
    Assert.Equal(visible, played);
  }

  [Fact]
  public void ExcludedGroups_AreIgnoredWithoutGroupFilter()
  {
    RequireDatabase();

    Assert.Equal(["both", "only first", "only second"], Titles(new TagFilter { ExcludedGroups = [first, second] }, filterByGroups: false));
  }

  [Fact]
  public void InvertGenres_ReturnsRecordsWithOtherOrNoGenre()
  {
    RequireDatabase();

    Assert.Equal(["both", "only second"], Titles(new TagFilter { Genres = [rock], Inverted = [FilterNames.Genres] }));

  }

  [Fact]
  public void Names_ReturnRecordsWhoseTagContainsOneOfThem()
  {
    RequireDatabase();

    Assert.Equal(["both"], Titles(new TagFilter { GenreNames = ["JAZ", "pop"] }));
    Assert.Equal(["both", "only second"], Titles(new TagFilter { ArtistNames = ["ing"] }));
    Assert.Equal(["only first", "only second"], Titles(new TagFilter { GenreNames = ["jaz"], Inverted = [FilterNames.Genres] }));
  }

  [Fact]
  public void InvertedGroups_ReturnRecordsInNoneOfThem()
  {
    RequireDatabase();

    Assert.Equal(["only second"], Titles(new TagFilter { Groups = [first], Inverted = [FilterNames.Groups] }, filterByGroups: false));
    Assert.Equal(["only first"], Titles(new TagFilter { Groups = [second], Inverted = ["GROUPS"] }, filterByGroups: false));
  }

  [Fact]
  public void InvertedAndNormalCategories_AreCombined()
  {
    RequireDatabase();

    Assert.Equal(["only second"], Titles(new TagFilter { Genres = [jazz], Inverted = [FilterNames.Genres], Artists = [singer] }));
    Assert.Equal(["only first"], Titles(new TagFilter { Artists = [singer], Inverted = [FilterNames.Artists] }));
  }
}
