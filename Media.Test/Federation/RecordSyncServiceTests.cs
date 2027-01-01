using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Extensions;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Infrastructure.Services.Federation;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Federation;

public class RecordSyncServiceTests
{
  private readonly Guid selected = Guid.NewGuid();
  private readonly Guid inFolder = Guid.NewGuid();
  private readonly RecordFolder folder = new() { Year = 2024 };
  private readonly Mock<IFederationSyncService> sync = new();
  private readonly RecordSyncService service;

  public RecordSyncServiceTests()
  {
    service = new RecordSyncService(sync.Object, Mock.Of<IFederationLinkRepository>(), Mock.Of<IFederationJobRepository>(),
      Mock.Of<IRecordRepository>(r => r.GetRecords(folder) == new List<Guid> { selected, inFolder }));
  }

  [Fact]
  public async Task Synchronize_SendsOnlySelectedRecordsAgainAfterTheyWereRevoked()
  {
    sync.Setup(s => s.Synchronize(It.Is<IEnumerable<Guid>>(ids => ids.Single() == selected), null, true)).ReturnsAsync(new SyncResult(1, 2));
    sync.Setup(s => s.Synchronize(It.Is<IEnumerable<Guid>>(ids => ids.Single() == inFolder), null, false)).ReturnsAsync(new SyncResult(3, 4));

    Assert.Equal(new SyncResult(4, 6), await service.Synchronize([selected], [folder], null));
  }

  [Fact]
  public async Task Synchronize_WithoutFolders_SynchronizesOnce()
  {
    sync.Setup(s => s.Synchronize(It.IsAny<IEnumerable<Guid>>(), null, true)).ReturnsAsync(new SyncResult(1, 0));

    Assert.Equal(new SyncResult(1, 0), await service.Synchronize([selected], [], null));
    sync.Verify(s => s.Synchronize(It.IsAny<IEnumerable<Guid>>(), null, false), Times.Never);
  }

  [Fact]
  public async Task Revoke_IncludesTheRecordsOfTheFolders()
  {
    var peers = new List<Guid> { Guid.NewGuid() };
    sync.Setup(s => s.Revoke(It.Is<IEnumerable<Guid>>(ids => ids.ToHashSet().SetEquals(new[] { selected, inFolder })), peers)).ReturnsAsync(new SyncResult(2, 0));

    Assert.Equal(new SyncResult(2, 0), await service.Revoke([], [folder], peers));
  }

  [Fact]
  public void Rule_ContainsOnlyItsOwnGenresArtistsAndAlbums()
  {
    var genre = Guid.NewGuid();
    var rule = new Rule { Genres = [new Genre { GenreId = genre }] };

    Assert.True(rule.Contains(new LibraryReference()));
    Assert.True(rule.Contains(new LibraryReference { Genre = genre }));
    Assert.False(rule.Contains(new LibraryReference { Genre = Guid.NewGuid() }));
    Assert.False(rule.Contains(new LibraryReference { Genre = genre, Artist = Guid.NewGuid() }));
  }
}
