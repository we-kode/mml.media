using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Messaging;
using Media.Application.Contracts.Repositories.Sharing;
using Messages.Events;
using Rebus.Handlers;
using System.Net.Http;
using System.Threading.Tasks;

namespace Media.API.Services.ClientAccess;

/// <summary>
/// Deletes the favorites, the personal settings and the share links of a client and removes it from the recipients of
/// notifications after the client was deleted.
/// </summary>
public class ClientDataCleanupHandler(
  IFavoriteRepository favorites,
  IClientSettingsRepository settings,
  IShareLinkRepository shareLinks,
  INotificationRepository notifications,
  IAuthorizationClient authClient) : IHandleMessages<ClientStateUpdated>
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
      await shareLinks.DeleteOfClient(message.ClientId).ConfigureAwait(false);
      await notifications.RemoveClient(message.ClientId).ConfigureAwait(false);
    }
  }
}
