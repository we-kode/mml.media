using Media.API.Services.ClientAccess;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Messaging;
using Media.Application.Contracts.Repositories.Sharing;
using Messages.Events;
using Moq;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

public class ClientDataCleanupHandlerTests
{
  private readonly Mock<IFavoriteRepository> repository = new();
  private readonly Mock<IClientSettingsRepository> settings = new();
  private readonly Mock<IShareLinkRepository> shareLinks = new();
  private readonly Mock<INotificationRepository> notifications = new();
  private readonly Mock<IAuthorizationClient> auth = new Mock<IAuthorizationClient>().GrantAll();

  private ClientDataCleanupHandler Handler() => new(repository.Object, settings.Object, shareLinks.Object, notifications.Object, auth.Object);

  [Fact]
  public async Task Handle_DeletedClientLosesItsFavoritesSettingsShareLinksAndNotifications()
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(false);

    await Handler().Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll("client"), Times.Once);
    settings.Verify(s => s.Delete("client"), Times.Once);
    shareLinks.Verify(s => s.DeleteOfClient("client"), Times.Once);
    notifications.Verify(n => n.RemoveClient("client"), Times.Once);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(null)]
  public async Task Handle_ExistingOrUncheckableClientKeepsItsData(bool? exists)
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(exists);

    await Handler().Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
    settings.Verify(s => s.Delete(It.IsAny<string>()), Times.Never);
    shareLinks.Verify(s => s.DeleteOfClient(It.IsAny<string>()), Times.Never);
    notifications.Verify(n => n.RemoveClient(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Handle_UnreachableIdentityKeepsData()
  {
    auth.Setup(a => a.Exists("client")).ThrowsAsync(new HttpRequestException());

    await Handler().Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
    settings.Verify(s => s.Delete(It.IsAny<string>()), Times.Never);
    shareLinks.Verify(s => s.DeleteOfClient(It.IsAny<string>()), Times.Never);
    notifications.Verify(n => n.RemoveClient(It.IsAny<string>()), Times.Never);
  }
}
