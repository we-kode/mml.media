using Media.Application.Models.ClientAccess;
using Media.DBContext;
using Media.Infrastructure.Repositories.ClientAccess;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlClientSettingsRepositoryTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;
  private SqlClientSettingsRepository repository = null!;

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
    repository = new SqlClientSettingsRepository(Context);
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

  private static ClientSettingsPayload Payload(string theme) => new()
  {
    Version = 1,
    Categories = ["appearance"],
    Values = new() { ["appearance"] = JsonSerializer.SerializeToElement(new { themeMode = theme }) },
  };

  private static string? Theme(ClientSettingsPayload? payload) => payload?.Values["appearance"].GetProperty("themeMode").GetString();

  [Fact]
  public void Load_ReturnsNothingForUnknownClient()
  {
    RequireDatabase();

    var settings = repository.Load("client");

    Assert.Null(settings.Payload);
    Assert.Equal(0, settings.TransferRevision);
  }

  [Fact]
  public async Task Save_CreatesAndReplacesSettings()
  {
    RequireDatabase();

    Assert.True(await repository.Save("client", Payload("dark"), 0));
    Assert.True(await repository.Save("client", Payload("light"), 0));

    Assert.Equal("light", Theme(repository.Load("client").Payload));
  }

  [Fact]
  public async Task Save_CreatesSettingsWithAnyRevision()
  {
    RequireDatabase();

    Assert.True(await repository.Save("client", Payload("dark"), 3));

    var settings = repository.Load("client");
    Assert.Equal("dark", Theme(settings.Payload));
    Assert.Equal(0, settings.TransferRevision);
  }

  [Fact]
  public async Task Save_KeepsTheValuesAsSent()
  {
    RequireDatabase();
    var payload = Payload("dark");
    payload.Values["list"] = JsonSerializer.SerializeToElement(new { genre = true, unknown = new[] { 1, 2 } });

    await repository.Save("client", payload, 0);

    var values = repository.Load("client").Payload!.Values["list"];
    Assert.True(values.GetProperty("genre").GetBoolean());
    Assert.Equal(2, values.GetProperty("unknown").GetArrayLength());
  }

  [Fact]
  public async Task Save_IsRejectedWithOutdatedTransferRevision()
  {
    RequireDatabase();
    await repository.Save("old", Payload("dark"), 0);
    await repository.Save("new", Payload("light"), 0);
    await repository.Transfer("old", "new");

    Assert.False(await repository.Save("new", Payload("light"), 0));
    Assert.True(await repository.Save("new", Payload("system"), 1));
    Assert.Equal("system", Theme(repository.Load("new").Payload));
  }

  [Fact]
  public async Task Delete_RemovesOnlySettingsOfTheClient()
  {
    RequireDatabase();
    await repository.Save("client", Payload("dark"), 0);
    await repository.Save("other", Payload("dark"), 0);

    await repository.Delete("client");

    Assert.Null(repository.Load("client").Payload);
    Assert.NotNull(repository.Load("other").Payload);
  }

  [Fact]
  public async Task Transfer_ReplacesSettingsOfTargetAndIncreasesRevision()
  {
    RequireDatabase();
    await repository.Save("old", Payload("dark"), 0);

    Assert.True(await repository.Transfer("old", "new"));
    Assert.True(await repository.Transfer("old", "new"));

    var settings = repository.Load("new");
    Assert.Equal("dark", Theme(settings.Payload));
    Assert.Equal(2, settings.TransferRevision);
    Assert.Equal("dark", Theme(repository.Load("old").Payload));
  }

  [Fact]
  public async Task Transfer_WithoutSourceSettingsChangesNothing()
  {
    RequireDatabase();
    await repository.Save("new", Payload("light"), 0);

    Assert.False(await repository.Transfer("old", "new"));

    var settings = repository.Load("new");
    Assert.Equal("light", Theme(settings.Payload));
    Assert.Equal(0, settings.TransferRevision);
  }
}
