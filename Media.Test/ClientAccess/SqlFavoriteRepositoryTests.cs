using Media.Application.Models.ClientAccess;
using Media.Application.Models.Recordings;
using Media.Application.Types.ClientAccess;
using Media.DBContext;
using Media.DBContext.Constants;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.ClientAccess;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlFavoriteRepositoryTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;
  private SqlFavoriteRepository repository = null!;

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
    repository = new SqlFavoriteRepository(Context);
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

  private static FavoriteChange Upsert(Guid list, string name) => new() { Type = FavoriteChangeType.UpsertList, ListId = list, Name = name };

  private static FavoriteChange DeleteList(Guid list) => new() { Type = FavoriteChangeType.DeleteList, ListId = list };

  private static FavoriteChange Add(Guid list, Guid record, string title = "Title") =>
    new() { Type = FavoriteChangeType.AddEntry, ListId = list, RecordId = record, Checksum = $"sum-{record}", Title = title };

  private static FavoriteChange Remove(Guid list, Guid record) => new() { Type = FavoriteChangeType.RemoveEntry, ListId = list, RecordId = record };

  private IList<Guid> Records(string client, Guid list) => [.. repository.Entries(client, list, 0, 1000)!.Items.Select(e => e.RecordId).Order()];

  [Fact]
  public async Task Apply_CreatesRenamesAndFillsLists()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    var record = Guid.NewGuid();

    await repository.Apply("client", [Upsert(list, "A"), Add(list, record), Upsert(list, "B")]);

    var lists = repository.Lists("client", 0, 10);
    Assert.Equal("B", Assert.Single(lists.Items).Name);
    var entry = Assert.Single(repository.Entries("client", list, 0, 10)!.Items);
    Assert.Equal((record, $"sum-{record}", "Title"), (entry.RecordId, entry.Checksum, entry.Title));
  }

  [Fact]
  public async Task Export_ReturnsAllListsWithTheirEntriesOfTheClientOnly()
  {
    RequireDatabase();
    var first = Guid.NewGuid();
    var second = Guid.NewGuid();
    var record = Guid.NewGuid();
    await repository.Apply("client", [Upsert(first, "B"), Upsert(second, "A"), Add(first, record)]);
    await repository.Apply("other", [Upsert(Guid.NewGuid(), "C")]);

    var lists = repository.Export("client");

    Assert.Equal(["A", "B"], lists.Select(l => l.Name));
    Assert.Empty(lists[0].Entries);
    Assert.Equal(record, Assert.Single(lists[1].Entries).RecordId);
  }

  [Fact]
  public async Task Apply_SameChangesTwiceHaveNoFurtherEffect()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    var removed = Guid.NewGuid();
    var kept = Guid.NewGuid();
    IList<FavoriteChange> changes = [Upsert(list, "A"), Add(list, removed), Add(list, kept), Remove(list, removed)];

    await repository.Apply("client", changes);
    await repository.Apply("client", changes);

    Assert.Equal([kept], Records("client", list));
  }

  [Fact]
  public async Task Apply_EntryRemovedAndAddedAgainInOneBatchIsKept()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    var record = Guid.NewGuid();
    await repository.Apply("client", [Upsert(list, "A"), Add(list, record)]);

    await repository.Apply("client", [Remove(list, record), Add(list, record, "New")]);

    Assert.Equal("New", Assert.Single(repository.Entries("client", list, 0, 10)!.Items).Title);
  }

  [Fact]
  public async Task Apply_ListDeletedAndCreatedAgainInOneBatchIsEmpty()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    await repository.Apply("client", [Upsert(list, "A"), Add(list, Guid.NewGuid())]);

    await repository.Apply("client", [DeleteList(list), Upsert(list, "A")]);

    Assert.Empty(Records("client", list));
  }

  [Fact]
  public async Task Apply_DeletedListLosesItsEntriesAndUnknownListsIgnoreEntries()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    await repository.Apply("client", [Upsert(list, "A"), Add(list, Guid.NewGuid())]);

    await repository.Apply("client", [DeleteList(list), Add(list, Guid.NewGuid()), Add(Guid.NewGuid(), Guid.NewGuid())]);

    Assert.Equal(0, repository.Lists("client", 0, 10).TotalCount);
    Assert.Null(repository.Entries("client", list, 0, 10));
    using var context = Context();
    Assert.False(context.FavoriteEntries.Any(e => e.ClientId == "client"));
  }

  [Fact]
  public async Task Apply_ClientsCanNotChangeListsOfOtherClients()
  {
    RequireDatabase();
    var list = Guid.NewGuid();
    var record = Guid.NewGuid();
    await repository.Apply("owner", [Upsert(list, "Mine"), Add(list, record)]);

    await repository.Apply("other", [Upsert(list, "Stolen"), Remove(list, record), DeleteList(list)]);

    Assert.Equal("Mine", Assert.Single(repository.Lists("owner", 0, 10).Items).Name);
    Assert.Equal([record], Records("owner", list));
    Assert.Null(repository.Entries("other", list, 0, 10));
  }

  [Fact]
  public async Task Lists_AreOrderedByNameAndLoadedInChunks()
  {
    RequireDatabase();
    await repository.Apply("client", [Upsert(Guid.NewGuid(), "C"), Upsert(Guid.NewGuid(), "A"), Upsert(Guid.NewGuid(), "B")]);

    var chunk = repository.Lists("client", 1, 1);

    Assert.Equal(3, chunk.TotalCount);
    Assert.Equal("B", Assert.Single(chunk.Items).Name);
  }

  [Fact]
  public async Task Transfer_CopiesListsMergesByNameAndIncreasesRevision()
  {
    RequireDatabase();
    var oldShared = Guid.NewGuid();
    var oldOwn = Guid.NewGuid();
    var newShared = Guid.NewGuid();
    var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    await repository.Apply("old", [Upsert(oldShared, "Shared"), Add(oldShared, a), Add(oldShared, b), Upsert(oldOwn, "Own"), Add(oldOwn, c)]);
    await repository.Apply("new", [Upsert(newShared, "Shared"), Add(newShared, a)]);

    Assert.Equal(2, await repository.Transfer("old", "new"));

    var lists = repository.Lists("new", 0, 10).Items;
    Assert.Equal(["Own", "Shared"], lists.Select(l => l.Name));
    Assert.Equal(new[] { a, b }.Order(), Records("new", newShared));
    Assert.Equal([c], Records("new", lists.Single(l => l.Name == "Own").Id));
    Assert.Equal(1, repository.TransferRevision("new"));
    Assert.Equal(2, repository.Lists("old", 0, 10).TotalCount);
  }

  [Fact]
  public async Task Transfer_MergesSourceListsWithTheSameName()
  {
    RequireDatabase();
    var first = Guid.NewGuid();
    var second = Guid.NewGuid();
    var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    await repository.Apply("old", [Upsert(first, "Same"), Add(first, a), Add(first, b), Upsert(second, "Same"), Add(second, b), Add(second, c)]);

    Assert.Equal(2, await repository.Transfer("old", "new"));

    var list = Assert.Single(repository.Lists("new", 0, 10).Items);
    Assert.Equal(new[] { a, b, c }.Order(), Records("new", list.Id));
  }

  [Fact]
  public async Task Transfer_NothingToCopyKeepsRevision()
  {
    RequireDatabase();

    Assert.Equal(0, await repository.Transfer("old", "new"));

    Assert.Equal(0, repository.TransferRevision("new"));
  }

  [Fact]
  public async Task DeleteAll_RemovesOnlyTheFavoritesOfTheClient()
  {
    RequireDatabase();
    await repository.Apply("client", [Upsert(Guid.NewGuid(), "A")]);
    await repository.Apply("other", [Upsert(Guid.NewGuid(), "B")]);
    await repository.Apply("source", [Upsert(Guid.NewGuid(), "C")]);
    await repository.Transfer("source", "client");

    await repository.DeleteAll("client");

    Assert.Equal(0, repository.Lists("client", 0, 10).TotalCount);
    Assert.Equal(0, repository.TransferRevision("client"));
    Assert.Equal(1, repository.Lists("other", 0, 10).TotalCount);
  }

  // fills the list of the client with generated entries, so the limits are reached without many requests.
  private async Task Fill(string client, Guid list, int count)
  {
    using var context = Context();
    await context.Database.ExecuteSqlInterpolatedAsync($@"
      INSERT INTO public.favorite_entries (client_id, list_id, record_id, checksum, title)
      SELECT {client}, {list}, gen_random_uuid(), 'sum', NULL FROM generate_series(1, {count})");
  }

  [Fact]
  public async Task Apply_NewListsBeyondTheLimitAreIgnored()
  {
    RequireDatabase();
    var lists = Enumerable.Range(0, FavoriteLimits.Lists).Select(i => Upsert(Guid.NewGuid(), $"L{i}")).ToList();
    Assert.False(await repository.Apply("client", [.. lists.Take(500)]));
    Assert.False(await repository.Apply("client", [.. lists.Skip(500)]));

    Assert.True(await repository.Apply("client", [Upsert(Guid.NewGuid(), "Too many")]));
    Assert.False(await repository.Apply("client", [Upsert(lists[0].ListId, "Renamed")]));

    Assert.Equal(FavoriteLimits.Lists, repository.Lists("client", 0, 10).TotalCount);
  }

  [Fact]
  public async Task Apply_EntriesBeyondTheLimitAreIgnoredAndRemovalsMakeRoom()
  {
    RequireDatabase();
    var full = Guid.NewGuid();
    var other = Guid.NewGuid();
    await repository.Apply("client", [Upsert(full, "Full"), Upsert(other, "Other")]);
    await Fill("client", full, FavoriteLimits.Entries);

    Assert.True(await repository.Apply("client", [Add(other, Guid.NewGuid())]));
    Assert.Empty(Records("client", other));

    var record = Guid.NewGuid();
    Assert.False(await repository.Apply("client", [DeleteList(full), Add(other, record)]));
    Assert.Equal([record], Records("client", other));
  }

  [Fact]
  public async Task Transfer_CopiesOnlyUpToTheLimitOfTheTarget()
  {
    RequireDatabase();
    var full = Guid.NewGuid();
    var source = Guid.NewGuid();
    await repository.Apply("new", [Upsert(full, "Full")]);
    await Fill("new", full, FavoriteLimits.Entries - 2);
    await repository.Apply("old", [Upsert(source, "Old"), Add(source, Guid.NewGuid()), Add(source, Guid.NewGuid()), Add(source, Guid.NewGuid())]);

    await repository.Transfer("old", "new");

    var copied = repository.Lists("new", 0, 10).Items.Single(l => l.Name == "Old");
    Assert.Equal(2, repository.Entries("new", copied.Id, 0, 10)!.TotalCount);
  }
}
