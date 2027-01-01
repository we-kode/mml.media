using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Messaging;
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
public sealed class SqlClientDataCleanupTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;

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
  public async Task RemoveClient_KeepsNotificationsOfOtherRecipientsAndDeletesTheOnesWithoutRecipients()
  {
    RequireDatabase();
    using (var context = Context())
    {
      context.Notifications.AddRange(
        new Notification { NotificationId = Guid.NewGuid(), Title = "only", ClientIds = ["client"] },
        new Notification { NotificationId = Guid.NewGuid(), Title = "shared", ClientIds = ["client", "other"] },
        new Notification { NotificationId = Guid.NewGuid(), Title = "group", ClientIds = ["client"], Groups = [new Group { GroupId = Guid.NewGuid(), Name = "G" }] },
        new Notification { NotificationId = Guid.NewGuid(), Title = "all" });
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var repository = new SqlNotificationRepository(Context);
    Assert.Equal(["group", "only", "shared"], repository.AddressedTo("client").Select(n => n.Title).Order());

    await repository.RemoveClient("client");

    using var check = Context();
    var left = check.Notifications.OrderBy(n => n.Title).ToList();
    Assert.Equal(["all", "group", "shared"], left.Select(n => n.Title));
    Assert.All(left, n => Assert.DoesNotContain("client", n.ClientIds));
    Assert.Empty(repository.AddressedTo("client"));
  }

  [Fact]
  public async Task DeleteOfAdmin_DeletesOnlyTheLinksOfTheAdmin()
  {
    RequireDatabase();
    var repository = new SqlShareLinkRepository(Context);
    var expires = DateTime.UtcNow.AddDays(1);
    await repository.Create("deleted-admin", expires, false, false, "7", true, [Guid.NewGuid()]);
    await repository.Create("other-admin", expires, false, false, "8", true, [Guid.NewGuid()]);

    await repository.DeleteOfAdmin("7");

    Assert.Null(repository.Find("deleted-admin", DateTime.UtcNow));
    Assert.NotNull(repository.Find("other-admin", DateTime.UtcNow));
  }

  [Fact]
  public async Task DeleteOfClient_DeletesOnlyTheLinksOfTheClient()
  {
    RequireDatabase();
    var repository = new SqlShareLinkRepository(Context);
    var expires = DateTime.UtcNow.AddDays(1);
    await repository.Create("a", expires, false, false, "client", false, [Guid.NewGuid()]);
    await repository.Create("b", expires, false, false, "other", false, [Guid.NewGuid()]);

    await repository.DeleteOfClient("client");

    using var context = Context();
    Assert.Equal("other", Assert.Single(context.ShareLinks).CreatedBy);
  }
}
