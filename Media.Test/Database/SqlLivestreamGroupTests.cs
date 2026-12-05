using Media.Application.Contracts.Repositories;
using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Database;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlLivestreamGroupTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private readonly Guid group = Guid.NewGuid();
  private readonly Guid stream = Guid.NewGuid();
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
    var streamGroup = new Group { GroupId = group, Name = "Group" };
    context.Livestreams.Add(new Livestream { RecordId = stream, Title = "Radio", Groups = [streamGroup] });
    await context.SaveChangesAsync();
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

  [Fact]
  public void IsInGroup_ChecksTheGroupsOfTheStream()
  {
    RequireDatabase();

    Assert.True(repository.IsInGroup(stream, [group]));
    Assert.False(repository.IsInGroup(stream, [Guid.NewGuid()]));
  }

  [Fact]
  public void IsInGroup_IsFalseForAnUnknownStream()
  {
    RequireDatabase();

    Assert.False(repository.IsInGroup(Guid.NewGuid(), [group]));
  }

  [Fact]
  public void List_ForClientsHidesTheGroups()
  {
    RequireDatabase();

    var stream = Assert.Single(repository.List(null, true, [group], 0, 10).Items);

    Assert.Equal("Radio", stream.Title);
    Assert.Empty(stream.Groups);
  }

  [Fact]
  public void List_ForAdminsContainsTheGroups()
  {
    RequireDatabase();

    var stream = Assert.Single(repository.List(null, false, [], 0, 10).Items);

    Assert.Equal("Group", Assert.Single(stream.Groups).Name);
  }

  [Fact]
  public async Task InGroups_ReturnsTheStreamsInTheGroups()
  {
    RequireDatabase();

    Assert.Equal([stream], await repository.InGroups([stream, Guid.NewGuid()], [group]));
    Assert.Empty(await repository.InGroups([stream], [Guid.NewGuid()]));
  }
}
