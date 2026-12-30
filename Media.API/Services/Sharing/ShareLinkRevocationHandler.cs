using Media.Application.Contracts.Services.Sharing;
using Messages.Events;
using Rebus.Handlers;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

/// <summary>
/// Revokes the share links of a client, which contain records the client may not share anymore, after the client changed, e.g. its groups,
/// and the links of deleted admins.
/// </summary>
public class ShareLinkRevocationHandler(IShareLinkRevoker revoker) : IHandleMessages<ClientStateUpdated>, IHandleMessages<AdminPermissionsChanged>
{
  public async Task Handle(ClientStateUpdated message)
  {
    await revoker.RevokeUnallowed(message.ClientId).ConfigureAwait(false);
  }

  public async Task Handle(AdminPermissionsChanged message)
  {
    if (message.UserId is { } userId)
    {
      await revoker.RevokeOfDeletedAdmin(userId).ConfigureAwait(false);
    }
  }
}
