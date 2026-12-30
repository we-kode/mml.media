using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.DBContext;
using Media.Infrastructure.Repositories.Livestreaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using Npgsql;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Database;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlLivestreamSourceTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;
  private SqlLivestreamRepository repository = null!;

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
    repository = new SqlLivestreamRepository(Context, new Mock<IGroupRepository>().Object);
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

  private async Task<Guid> Add(LivestreamSourceType type, string? protectedSecret = "secret")
  {
    var id = Guid.NewGuid();
    await repository.Update(new LivestreamSettings
    {
      RecordId = id,
      Title = "Live",
      SourceType = type,
      Source = new LivestreamSource { Url = "https://radio.example/live", HeaderName = "X-Key", OnDemand = true, Inputs = [1, 2] },
      Enabled = true,
      Kind = LivestreamKind.Video,
    }, protectedSecret);
    return id;
  }

  [Fact]
  public async Task Update_StoresAndLoadsTheSource()
  {
    RequireDatabase();

    var id = await Add(LivestreamSourceType.HttpPull);

    var settings = repository.Load(id);
    Assert.Equal(LivestreamSourceType.HttpPull, settings.SourceType);
    Assert.Equal(("https://radio.example/live", "X-Key", true), (settings.Source.Url, settings.Source.HeaderName, settings.Source.OnDemand));
    Assert.Equal([1, 2], settings.Source.Inputs);
    Assert.True(settings.HasSecret);
    Assert.True(settings.Enabled);
    Assert.Equal(LivestreamKind.Video, settings.Kind);
    Assert.Equal("secret", repository.LoadProtectedSecret(id));
  }

  [Fact]
  public async Task RemoveProtectedSecret_RemovesOnlyTheCredentialsOfTheSource()
  {
    RequireDatabase();

    var id = await Add(LivestreamSourceType.HttpPull);
    var other = await Add(LivestreamSourceType.HttpPull);
    await repository.RemoveProtectedSecret(id);

    Assert.Null(repository.LoadProtectedSecret(id));
    Assert.False(repository.Load(id).HasSecret);
    Assert.Equal(("https://radio.example/live", LivestreamKind.Video), (repository.Load(id).Source.Url, repository.Load(id).Kind));
    Assert.Equal("secret", repository.LoadProtectedSecret(other));
  }

  [Fact]
  public async Task List_ContainsTheKind()
  {
    RequireDatabase();

    var id = await Add(LivestreamSourceType.HttpPull);

    Assert.Equal(LivestreamKind.Video, Assert.Single(repository.List(null, false, [], 0, 10).Items).Kind);
    Assert.Equal(id, repository.List(null, false, [], 0, 10).Items[0].RecordId);
  }

  [Fact]
  public async Task Update_ToPullSource_RemovesThePushCredentials()
  {
    RequireDatabase();

    var id = await Add(LivestreamSourceType.IcecastPush, null);
    await repository.SetPushSecretHash(id, "hash");
    Assert.True(repository.Load(id).HasPushSecret);

    var settings = repository.Load(id);
    await repository.Update(settings, null);
    Assert.True(repository.Load(id).HasPushSecret);

    settings.SourceType = LivestreamSourceType.HttpPull;
    await repository.Update(settings, null);
    Assert.False(repository.Load(id).HasPushSecret);
    Assert.False(repository.Load(id).HasSecret);
  }

  [Fact]
  public async Task SetEnabled_StartsAndStops()
  {
    RequireDatabase();

    var id = await Add(LivestreamSourceType.HttpPull);
    await repository.SetEnabled(id, false);
    Assert.False(repository.Load(id).Enabled);

    await repository.SetEnabled(id, true);
    Assert.True(repository.Load(id).Enabled);
  }

  [Fact]
  public async Task Migration_MovesUrlsIntoSourcesWithoutCredentials()
  {
    RequireDatabase();

    var withCredentials = Guid.NewGuid();
    var withoutUrl = Guid.NewGuid();
    using (var context = Context())
    {
      var migrator = context.GetService<IMigrator>();
      await migrator.MigrateAsync("20261205111006_Added_ClientSettings", TestContext.Current.CancellationToken);
      await context.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO public.livestreams (record_id, title, url, provider_type) VALUES ({withCredentials}, 'A', 'http://user:pa%24s@radio.example:8000/live?token=t1#x', 3), ({withoutUrl}, 'B', NULL, 0)",
        TestContext.Current.CancellationToken);
      await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    var migrated = repository.Load(withCredentials);
    Assert.Equal(LivestreamSourceType.HttpPull, migrated.SourceType);
    Assert.Equal("http://radio.example:8000/live", migrated.Source.Url);
    Assert.True(migrated.Source.OnDemand);
    Assert.True(migrated.Enabled);
    Assert.True(migrated.Migrated);
    Assert.False(migrated.HasSecret);
    var untouched = repository.Load(withoutUrl);
    Assert.Null(untouched.Source.Url);
    Assert.False(untouched.Migrated);

    using var check = Context();
    Assert.All(await check.Livestreams.Select(l => l.Source).ToListAsync(TestContext.Current.CancellationToken), source => Assert.DoesNotContain("user", source));
  }
}
