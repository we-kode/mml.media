using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Sharing;
using Microsoft.EntityFrameworkCore;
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
public sealed class SqlShareRuleTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private readonly Guid group = Guid.NewGuid();
  private string connection = string.Empty;
  private SqlShareRuleRepository repository = null!;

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
    context.Groups.Add(new Group { GroupId = group, Name = "Youth" });
    await context.SaveChangesAsync();
    repository = new SqlShareRuleRepository(Context);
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

  private Task<bool> Save(Guid? id, string? name) => repository.Save(id, name, [group], true, [], [], []);

  [Fact]
  public async Task Save_KeepsChangesAndRemovesName()
  {
    RequireDatabase();

    Assert.True(await Save(null, " Choir "));
    var rule = Assert.Single(repository.List(null, 0, 10).Items);
    Assert.Equal("Choir", rule.Name);

    Assert.True(await Save(rule.Id, null));
    Assert.Equal("Choir", repository.Load(rule.Id)!.Name);

    Assert.True(await Save(rule.Id, "Band"));
    Assert.Equal("Band", repository.Load(rule.Id)!.Name);

    Assert.True(await Save(rule.Id, " "));
    Assert.Null(repository.Load(rule.Id)!.Name);
  }

  [Fact]
  public async Task List_FindsRulesByNameAndGroup()
  {
    RequireDatabase();

    await Save(null, "Choir");
    await Save(null, null);

    Assert.Equal("Choir", Assert.Single(repository.List("hoi", 0, 10).Items).Name);
    Assert.Equal(2, repository.List("youth", 0, 10).Items.Count);
  }
}
