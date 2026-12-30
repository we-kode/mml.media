using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Types.Recordings;
using Media.DBContext;
using Media.Infrastructure.Repositories.Recordings;
using Microsoft.EntityFrameworkCore;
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
public sealed class SqlRecordOrderTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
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

  /// <summary>
  /// Adds records of three days. Several records of a day have the same date, like records whose date tag has no time.
  /// </summary>
  private async Task AddRecords()
  {
    using var context = Context();
    var random = new Random(4711);
    var records = new List<DBContext.Models.Record>();
    foreach (var day in new[] { new DateTime(2025, 3, 13), new DateTime(2025, 4, 7), new DateTime(2025, 12, 24) })
    {
      for (var i = 0; i < 12; i++)
      {
        var date = DateTime.SpecifyKind(day.AddHours(i % 3 == 0 ? i : 0), DateTimeKind.Utc);
        records.Add(new DBContext.Models.Record
        {
          RecordId = Guid.NewGuid(),
          Title = $"{day:yyyy-MM-dd} {i}",
          FilePath = $"{day:yyyyMMdd}-{i}.mp3",
          Checksum = Guid.NewGuid().ToString("N"),
          Date = date,
        });
      }
    }

    context.Records.AddRange(records.OrderBy(_ => random.Next()));
    await context.SaveChangesAsync();
  }

  [Fact]
  public async Task NextAndPrevious_FollowTheOrderOfTheList()
  {
    RequireDatabase();
    await AddRecords();
    var filter = new TagFilter();
    var list = repository.List(null, filter, false, [], 0, 100).Items.Select(r => r.RecordId).ToList();

    var next = new List<Guid> { list[0] };
    while (repository.Next(next[^1], null, filter, false, [], false, false) is { } record)
    {
      next.Add(record.RecordId);
    }

    var previous = new List<Guid> { list[^1] };
    while (repository.Previous(previous[^1], null, filter, false, [], false) is { } record)
    {
      previous.Add(record.RecordId);
    }

    Assert.Equal(list, next);
    Assert.Equal(list.AsEnumerable().Reverse(), previous);
  }

  [Theory]
  [InlineData(RecordSort.Album)]
  [InlineData(RecordSort.Artist)]
  public async Task NextAndUpcoming_FollowTheSortOfTheList(RecordSort sort)
  {
    RequireDatabase();
    using (var context = Context())
    {
      var albums = new[] { "Beta", "Alpha" }.Select(name => new DBContext.Models.Album { AlbumId = Guid.NewGuid(), AlbumName = name }).ToArray();
      var artists = new[] { "Zoe", "Adam" }.Select(name => new DBContext.Models.Artist { ArtistId = Guid.NewGuid(), Name = name }).ToArray();
      for (var i = 0; i < 9; i++)
      {
        context.Records.Add(new DBContext.Models.Record
        {
          RecordId = Guid.NewGuid(),
          Title = $"{i}",
          FilePath = $"{i}.mp3",
          Checksum = Guid.NewGuid().ToString("N"),
          Date = DateTime.SpecifyKind(new DateTime(2025, 1, 1 + i), DateTimeKind.Utc),
          Album = i % 3 == 0 ? null : albums[i % 2],
          Artist = i % 4 == 0 ? null : artists[i % 2],
        });
      }

      await context.SaveChangesAsync();
    }

    var filter = new TagFilter { Sort = sort };
    var list = repository.List(null, filter, false, [], 0, 100).Items.Select(r => r.RecordId).ToList();

    var next = new List<Guid> { list[0] };
    while (repository.Next(next[^1], null, filter, false, [], false, false) is { } record)
    {
      next.Add(record.RecordId);
    }

    Assert.Equal(list, next);
    Assert.Equal(list.Skip(1), repository.Upcoming(list[0], null, filter, false, [], false, 50).Select(r => r.RecordId));
    Assert.Equal(list[^1], repository.Previous(list[0], null, filter, false, [], true)!.RecordId);
  }

  [Fact]
  public async Task Peaks_AreStoredAndListedAsMissingUntilThen()
  {
    RequireDatabase();
    await AddRecords();
    var newest = repository.List(null, new TagFilter(), false, [], 0, 100).Items.MaxBy(r => r.Date)!.RecordId;

    Assert.Equal(36, repository.WithoutPeaks().Count);
    Assert.Equal(newest, repository.WithoutPeaks()[0]);
    Assert.Null(repository.Peaks(newest));

    repository.SavePeaks(newest, [1, 2]);
    repository.SavePeaks(newest, [3]);

    Assert.Equal([3], repository.Peaks(newest));
    Assert.DoesNotContain(newest, repository.WithoutPeaks());
  }

  [Fact]
  public async Task Upcoming_ListsTheRecordsNextPlays()
  {
    RequireDatabase();
    await AddRecords();
    var filter = new TagFilter();
    var list = repository.List(null, filter, false, [], 0, 100).Items.Select(r => r.RecordId).ToList();

    Assert.Equal(list.Skip(3).Take(5), repository.Upcoming(list[2], null, filter, false, [], false, 5).Select(r => r.RecordId));
    Assert.Equal(list.Skip(34), repository.Upcoming(list[33], null, filter, false, [], false, 5).Select(r => r.RecordId));
    Assert.Equal([list[35], list[0], list[1]], repository.Upcoming(list[34], null, filter, false, [], true, 3).Select(r => r.RecordId));
    Assert.Equal(list.Take(2), repository.Upcoming(Guid.NewGuid(), null, filter, false, [], false, 2).Select(r => r.RecordId));
  }

  [Fact]
  public async Task List_SortsByAlbumWithRecordsWithoutAlbumLast()
  {
    RequireDatabase();
    using (var context = Context())
    {
      var beta = new DBContext.Models.Album { AlbumId = Guid.NewGuid(), AlbumName = "Beta" };
      var alpha = new DBContext.Models.Album { AlbumId = Guid.NewGuid(), AlbumName = "Alpha" };
      DBContext.Models.Record Record(string title, DBContext.Models.Album? album, int day) => new()
      {
        RecordId = Guid.NewGuid(),
        Title = title,
        FilePath = $"{title}.mp3",
        Checksum = Guid.NewGuid().ToString("N"),
        Date = DateTime.SpecifyKind(new DateTime(2025, 1, day), DateTimeKind.Utc),
        Album = album,
      };
      context.Records.AddRange(
        Record("none", null, 9),
        Record("beta old", beta, 1),
        Record("alpha", alpha, 2),
        Record("beta new", beta, 5));
      await context.SaveChangesAsync();
    }

    var titles = repository.List(null, new TagFilter { Sort = RecordSort.Album }, false, [], 0, 10).Items.Select(r => r.Title);

    Assert.Equal(["alpha", "beta new", "beta old", "none"], titles);
  }

  [Fact]
  public async Task List_SortsByLanguageAndReturnsTheIdsOfTheTags()
  {
    RequireDatabase();
    var german = new DBContext.Models.Language { LanguageId = Guid.NewGuid(), Name = "de" };
    var artist = new DBContext.Models.Artist { ArtistId = Guid.NewGuid(), Name = "Choir" };
    using (var context = Context())
    {
      var english = new DBContext.Models.Language { LanguageId = Guid.NewGuid(), Name = "en" };
      DBContext.Models.Record Record(string title, DBContext.Models.Language? language) => new()
      {
        RecordId = Guid.NewGuid(),
        Title = title,
        FilePath = $"{title}.mp3",
        Checksum = Guid.NewGuid().ToString("N"),
        Date = DateTime.SpecifyKind(new DateTime(2025, 1, 1), DateTimeKind.Utc),
        Language = language,
        Artist = artist,
      };
      context.Records.AddRange(Record("none", null), Record("english", english), Record("german", german));
      await context.SaveChangesAsync();
    }

    var records = repository.List(null, new TagFilter { Sort = RecordSort.Language }, false, [], 0, 10).Items;

    Assert.Equal(["german", "english", "none"], records.Select(r => r.Title));
    Assert.Equal(german.LanguageId, records[0].LanguageId);
    Assert.Equal(artist.ArtistId, records[0].ArtistId);
  }

  [Fact]
  public async Task List_KeepsTheOrderAcrossPages()
  {
    RequireDatabase();
    await AddRecords();
    var filter = new TagFilter();
    var all = repository.List(null, filter, false, [], 0, 100).Items.Select(r => r.RecordId).ToList();

    var paged = Enumerable.Range(0, 6)
      .SelectMany(page => repository.List(null, filter, false, [], page * 6, 6).Items.Select(r => r.RecordId))
      .ToList();

    Assert.Equal(all, paged);
  }
}
