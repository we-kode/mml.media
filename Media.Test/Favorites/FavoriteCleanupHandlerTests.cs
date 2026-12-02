using Media.API.Services;
using Media.Application.Contracts.Repositories;
using Messages.Events;
using Moq;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Favorites;

public class FavoriteCleanupHandlerTests
{
  private readonly Mock<IFavoriteRepository> repository = new();
  private readonly Mock<IAuthorizationClient> auth = new();

  [Fact]
  public async Task Handle_DeletedClientLosesItsFavorites()
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(false);

    await new FavoriteCleanupHandler(repository.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll("client"), Times.Once);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(null)]
  public async Task Handle_ExistingOrUncheckableClientKeepsItsFavorites(bool? exists)
  {
    auth.Setup(a => a.Exists("client")).ReturnsAsync(exists);

    await new FavoriteCleanupHandler(repository.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Handle_UnreachableIdentityKeepsFavorites()
  {
    auth.Setup(a => a.Exists("client")).ThrowsAsync(new HttpRequestException());

    await new FavoriteCleanupHandler(repository.Object, auth.Object).Handle(new ClientStateUpdated("client"));

    repository.Verify(r => r.DeleteAll(It.IsAny<string>()), Times.Never);
  }
}
