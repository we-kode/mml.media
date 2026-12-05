using Media.API.Services;
using Media.Application.Contracts.Repositories;
using Messages.Events;
using Moq;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Favorites;

public class ClientDataCleanupHandlerTests
{
  private readonly Mock<IFavoriteRepository> repository = new();
  private readonly Mock<IClientSettingsRepository> settings = new();
  private readonly Mock<IAuthorizationClient> auth = new();

  [Fact]
  public async Task Handle_DeletedClientLosesItsFavoritesAndSettings()
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(false);

    await new ClientDataCleanupHandler(repository.Object, settings.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll("client"), Times.Once);
    settings.Verify(s => s.Delete("client"), Times.Once);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(null)]
  public async Task Handle_ExistingOrUncheckableClientKeepsItsData(bool? exists)
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(exists);

    await new ClientDataCleanupHandler(repository.Object, settings.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
    settings.Verify(s => s.Delete(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Handle_UnreachableIdentityKeepsData()
  {
    auth.Setup(a => a.Exists("client")).ThrowsAsync(new HttpRequestException());

    await new ClientDataCleanupHandler(repository.Object, settings.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
    settings.Verify(s => s.Delete(It.IsAny<string>()), Times.Never);
  }
}
