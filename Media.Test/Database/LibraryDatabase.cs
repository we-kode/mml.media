using Media.Application.Constants;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Federation;
using Media.Infrastructure.Repositories.Library;
using Media.Infrastructure.Services.Library;
using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Record = Media.DBContext.Models.Record;

namespace Media.Test.Database;

/// <summary>
/// Database with the services of the library. Runs against a PostgreSQL server, whose connection string is set in the environment variable
/// MEDIA_TEST_DATABASE. Each test creates and drops its own database.
/// </summary>
public abstract class LibraryDatabase : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;

  protected Mock<IFederationAuditLogger> Audit { get; } = new();

  protected SqlLibraryRepository Library { get; private set; } = null!;

  protected SqlCoverRepository Covers { get; private set; } = null!;

  protected LibraryService Service { get; private set; } = null!;

  protected ApplicationDBContext Context() =>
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
    Library = new SqlLibraryRepository(Context);
    Covers = new SqlCoverRepository(Context);
    Service = new LibraryService(Library, new SqlFederationJobRepository(Context), Audit.Object);
  }

  public async ValueTask DisposeAsync()
  {
    GC.SuppressFinalize(this);
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    using var context = Context();
    NpgsqlConnection.ClearPool((NpgsqlConnection)context.Database.GetDbConnection());
    await context.Database.EnsureDeletedAsync();
  }

  protected static void RequireDatabase() => Assert.SkipWhen(string.IsNullOrEmpty(Server), "MEDIA_TEST_DATABASE is not set.");

  protected async Task<T> Add<T>(T entity) where T : class
  {
    using var context = Context();
    context.Update(entity);
    await context.SaveChangesAsync();
    return entity;
  }

  protected Task<Record> AddRecord(Genre? genre = null, Artist? artist = null, Album? album = null, string? cover = null, string? owner = null) => Add(new Record
  {
    Title = "Title",
    Checksum = Guid.NewGuid().ToString("N"),
    FilePath = "/records/",
    Date = DateTime.UtcNow,
    GenreId = genre?.GenreId,
    ArtistId = artist?.ArtistId,
    AlbumId = album?.AlbumId,
    Cover = cover,
    OwnerInstance = owner ?? Env.INSTANCE,
  });

  protected Task<FederationPeer> AddPeer() => Add(new FederationPeer { Instance = "beta", BaseUrl = "https://beta", Endpoint = "https://beta", JwksUri = "https://beta", State = (int)Application.Types.Federation.PeerState.Linked, CreatedAt = DateTime.UtcNow });

  protected Task<FederationRecordLink> AddLink(FederationPeer peer, Record record) => Add(new FederationRecordLink
  {
    PeerId = peer.PeerId,
    LocalRecordId = record.RecordId,
    RemoteRecordId = Guid.NewGuid(),
    Direction = (int)Application.Types.Federation.SyncDirection.Outgoing,
    TransactionId = Guid.NewGuid(),
    SyncedAt = DateTime.UtcNow,
  });

  protected void VerifyAnnounced(int entries) => Audit.Verify(a => a.Announce(It.Is<IEnumerable<AuditEntry>>(e => System.Linq.Enumerable.Count(e) == entries)));
}
