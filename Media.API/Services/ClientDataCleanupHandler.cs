using Media.Application.Contracts.Repositories;
using Messages.Events;
using Rebus.Handlers;
using System.Net.Http;
using System.Threading.Tasks;

namespace Media.API.Services;

/// <summary>
/// Deletes the favorites and the personal settings of a client from the server after the client was deleted.
/// </summary>
public class ClientDataCleanupHandler(IFavoriteRepository favorites, IClientSettingsRepository settings, IAuthorizationClient authClient) : IHandleMessages<ClientStateUpdated>
{
  public async Task Handle(ClientStateUpdated message)
  {
    bool? exists;
    try
    {
      exists = await authClient.Exists(message.ClientId).ConfigureAwait(false);
    }
    catch (HttpRequestException)
    {
      return;
    }

    if (exists == false)
    {
      await favorites.DeleteAll(message.ClientId).ConfigureAwait(false);
      await settings.Delete(message.ClientId).ConfigureAwait(false);
    }
  }
}
