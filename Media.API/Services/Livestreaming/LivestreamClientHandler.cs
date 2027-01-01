using Media.API.Services.ClientAccess;
using Messages.Events;
using Rebus.Handlers;
using System.Net.Http;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Updates the groups of a listening client after it was changed or deleted, so its sessions of livestreams outside its groups are kicked.
/// </summary>
public class LivestreamClientHandler(LivestreamSessions sessions, IAuthorizationClient authClient) : IHandleMessages<ClientStateUpdated>
{
  public async Task Handle(ClientStateUpdated message)
  {
    if (!sessions.IsKnown(message.ClientId))
    {
      return;
    }

    try
    {
      if (await authClient.GetGroups(message.ClientId, false).ConfigureAwait(false) is { } groups)
      {
        sessions.SetGroups(message.ClientId, groups);
      }
    }
    catch (HttpRequestException)
    {
    }
  }
}
