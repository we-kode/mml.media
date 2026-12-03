using Media.Application.Contracts.Repositories;
using Media.DBContext;
using Media.Infrastructure.Repositories;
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
