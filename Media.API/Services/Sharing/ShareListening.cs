using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.Sharing;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

/// <summary>
/// Decides who may listen to the records of a share link. The first listener of a single use link receives a grant, which is needed to keep listening.
/// </summary>
public class ShareListening(IShareLinkRepository repository)
{
  /// <summary>
  /// Checks whether the holder of the grant may listen and uses up a single use link.
  /// </summary>
  /// <param name="link">The link.</param>
  /// <param name="grant">The grant the listener received before or null.</param>
  /// <returns>Whether listening is allowed and the new grant of the first listener of a single use link.</returns>
  public async Task<(bool Allowed, string? NewGrant)> Listen(ShareLink link, string? grant)
  {
    var now = DateTime.UtcNow;
    if (link.ListenGrantHash != null)
    {
      return (grant != null
        && now < link.ExpiresAt
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(ShareTokens.Hash(grant)), Encoding.UTF8.GetBytes(link.ListenGrantHash)), null);
    }

    if (!link.SingleUse)
    {
      return (true, null);
    }

    var secret = ShareTokens.Create();
    return await repository.TryUseForListening(link.Id, now, ShareTokens.Hash(secret)).ConfigureAwait(false) ? (true, secret) : (false, null);
  }
}
