using Media.API.Services.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Contracts.Services.Sharing;
using Media.Application.Models.Sharing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

public class ShareLinkRevoker(
  IShareLinkRepository linkRepository,
  IShareRuleRepository ruleRepository,
  IRecordRepository recordRepository,
  IAuthorizationClient authClient) : IShareLinkRevoker
{
  public async Task RevokeUnallowed(string? clientId = null)
  {
    var revoked = new List<Guid>();
    foreach (var creator in linkRepository.GetActiveOfClients(clientId, DateTime.UtcNow).GroupBy(l => l.CreatedBy))
    {
      revoked.AddRange((await Unallowed(creator.Key, [.. creator]).ConfigureAwait(false)).Select(l => l.Id));
    }

    if (revoked.Count > 0)
    {
      await linkRepository.Revoke(revoked).ConfigureAwait(false);
    }
  }

  public async Task<bool> KeepIfAllowed(ShareLink link, bool cached = false)
  {
    if (link.CreatedByAdmin)
    {
      // the check of the page, which precedes listening, is current
      return cached || !long.TryParse(link.CreatedBy, out var userId) || !await RevokeIfDeleted(userId).ConfigureAwait(false);
    }

    if ((cached && (await Unallowed(link.CreatedBy, [link], cached: true).ConfigureAwait(false)).Count == 0)
      || (await Unallowed(link.CreatedBy, [link]).ConfigureAwait(false)).Count == 0)
    {
      return true;
    }

    await linkRepository.Revoke([link.Id]).ConfigureAwait(false);
    return false;
  }

  public Task RevokeOfDeletedAdmin(long userId) => RevokeIfDeleted(userId);

  private async Task<bool> RevokeIfDeleted(long userId)
  {
    try
    {
      if (await authClient.AdminExists(userId).ConfigureAwait(false) != false)
      {
        return false;
      }
    }
    catch (HttpRequestException)
    {
      return false;
    }

    await linkRepository.DeleteOfAdmin(userId.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
    return true;
  }

  // returns the links of the creator, which contain an existing record the creator may not share anymore.
  private async Task<IList<ShareLink>> Unallowed(string creator, IList<ShareLink> links, bool cached = false)
  {
    List<Guid>? groups;
    try
    {
      // unless cached groups are requested: the cache may not be cleared yet, when the groups of the client changed.
      groups = await authClient.GetGroups(creator, cached).ConfigureAwait(false);
    }
    catch (HttpRequestException)
    {
      return [];
    }

    if (groups == null)
    {
      return [];
    }

    var existing = recordRepository.GetExistingIds(links.SelectMany(l => l.RecordIds).Distinct()).ToHashSet();
    var allowed = ruleRepository.FilterShareable(existing, groups).ToHashSet();
    return [.. links.Where(l => l.RecordIds.Any(id => existing.Contains(id) && !allowed.Contains(id)))];
  }
}
