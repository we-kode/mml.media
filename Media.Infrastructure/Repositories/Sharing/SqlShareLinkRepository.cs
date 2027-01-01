using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.Sharing;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DBShareLink = Media.DBContext.Models.ShareLink;

namespace Media.Infrastructure.Repositories.Sharing;

public class SqlShareLinkRepository(Func<ApplicationDBContext> contextFactory) : IShareLinkRepository
{
  public async Task Create(string tokenHash, DateTime expiresAt, bool singleUse, bool allowListening, string createdBy, bool createdByAdmin, IList<Guid> recordIds)
  {
    using var context = contextFactory();
    context.ShareLinks.Add(new DBShareLink
    {
      TokenHash = tokenHash,
      CreatedAt = DateTime.UtcNow,
      ExpiresAt = expiresAt,
      SingleUse = singleUse,
      AllowListening = allowListening,
      CreatedBy = createdBy,
      CreatedByAdmin = createdByAdmin,
      RecordIds = [.. recordIds],
    });
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public ShareLink? Find(string tokenHash, DateTime now)
  {
    using var context = contextFactory();
    var link = context.ShareLinks.FirstOrDefault(l => l.TokenHash == tokenHash && l.ExpiresAt > now && l.UsedAt == null);
    return link == null ? null : Map(link);
  }

  public ShareLink? FindForListening(string tokenHash, DateTime now)
  {
    using var context = contextFactory();
    var link = Active(context.ShareLinks, now).FirstOrDefault(l => l.TokenHash == tokenHash);
    return link == null ? null : Map(link);
  }

  public async Task<bool> TryUse(Guid id, DateTime now)
  {
    using var context = contextFactory();
    var links = context.ShareLinks.Where(l => l.ShareLinkId == id && l.ExpiresAt > now && l.UsedAt == null);
    var link = await links.Select(l => new { l.SingleUse }).FirstOrDefaultAsync().ConfigureAwait(false);
    if (link == null)
    {
      return false;
    }

    if (!link.SingleUse)
    {
      return true;
    }

    return await links.ExecuteUpdateAsync(s => s.SetProperty(l => l.UsedAt, now)).ConfigureAwait(false) == 1;
  }

  public async Task<bool> TryUseForListening(Guid id, DateTime now, string listenGrantHash)
  {
    using var context = contextFactory();
    return await context.ShareLinks
      .Where(l => l.ShareLinkId == id && l.SingleUse && l.ExpiresAt > now && l.UsedAt == null)
      .ExecuteUpdateAsync(s => s
        .SetProperty(l => l.UsedAt, now)
        .SetProperty(l => l.ListenGrantHash, listenGrantHash))
      .ConfigureAwait(false) == 1;
  }

  public IList<ShareLinkInfo> GetActive(string createdBy, DateTime now)
  {
    using var context = contextFactory();
    return [.. Active(context.ShareLinks, now)
      .Where(l => l.CreatedBy == createdBy)
      .OrderByDescending(l => l.CreatedAt)
      .Select(l => new ShareLinkInfo(l.ShareLinkId, l.CreatedAt, l.ExpiresAt, l.SingleUse, l.RecordIds.Count, l.AllowListening))];
  }

  public async Task<bool> Delete(Guid id, string createdBy)
  {
    using var context = contextFactory();
    return await context.ShareLinks
      .Where(l => l.ShareLinkId == id && l.CreatedBy == createdBy)
      .ExecuteDeleteAsync()
      .ConfigureAwait(false) == 1;
  }

  public IList<ShareLink> GetActiveOfClients(string? createdBy, DateTime now)
  {
    using var context = contextFactory();
    return [.. Active(context.ShareLinks, now)
      .Where(l => !l.CreatedByAdmin && (createdBy == null || l.CreatedBy == createdBy))
      .AsEnumerable()
      .Select(Map)];
  }

  public Task DeleteOfClient(string clientId) => DeleteOf(clientId, false);

  public Task DeleteOfAdmin(string userId) => DeleteOf(userId, true);

  private async Task DeleteOf(string createdBy, bool createdByAdmin)
  {
    using var context = contextFactory();
    await context.ShareLinks
      .Where(l => l.CreatedByAdmin == createdByAdmin && l.CreatedBy == createdBy)
      .ExecuteDeleteAsync()
      .ConfigureAwait(false);
  }

  public async Task Revoke(IList<Guid> ids)
  {
    using var context = contextFactory();
    await context.ShareLinks
      .Where(l => ids.Contains(l.ShareLinkId))
      .ExecuteDeleteAsync()
      .ConfigureAwait(false);
  }

  public async Task RemoveExpired(DateTime now)
  {
    using var context = contextFactory();
    await Removable(context.ShareLinks, now).ExecuteDeleteAsync().ConfigureAwait(false);
  }

  /// <summary>
  /// Filters the links, which are not expired and either not used or used with a listen grant.
  /// </summary>
  /// <param name="links">The links to be filtered.</param>
  /// <param name="now">Current date.</param>
  /// <returns>The active links.</returns>
  public static IQueryable<DBShareLink> Active(IQueryable<DBShareLink> links, DateTime now)
  {
    return links.Where(l => l.ExpiresAt > now && (l.UsedAt == null || l.ListenGrantHash != null));
  }

  /// <summary>
  /// Filters the links, which are expired or used without a listen grant.
  /// </summary>
  /// <param name="links">The links to be filtered.</param>
  /// <param name="now">Current date.</param>
  /// <returns>The links, which can be removed.</returns>
  public static IQueryable<DBShareLink> Removable(IQueryable<DBShareLink> links, DateTime now)
  {
    return links.Where(l => l.ExpiresAt <= now || (l.UsedAt != null && l.ListenGrantHash == null));
  }

  private static ShareLink Map(DBShareLink link)
  {
    return new ShareLink
    {
      Id = link.ShareLinkId,
      SingleUse = link.SingleUse,
      ExpiresAt = link.ExpiresAt,
      CreatedBy = link.CreatedBy,
      CreatedByAdmin = link.CreatedByAdmin,
      AllowListening = link.AllowListening,
      ListenGrantHash = link.ListenGrantHash,
      RecordIds = link.RecordIds,
    };
  }
}
