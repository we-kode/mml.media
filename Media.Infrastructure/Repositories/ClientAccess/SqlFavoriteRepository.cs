using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Media.Application.Types.ClientAccess;
using Media.DBContext;
using Media.DBContext.Constants;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using DBFavoriteEntry = Media.DBContext.Models.FavoriteEntry;
using DBFavoriteList = Media.DBContext.Models.FavoriteList;
using DBFavoriteState = Media.DBContext.Models.FavoriteState;

namespace Media.Infrastructure.Repositories.ClientAccess;

public class SqlFavoriteRepository(Func<ApplicationDBContext> contextFactory) : IFavoriteRepository
{
  public async Task<bool> Apply(string clientId, IList<FavoriteChange> changes)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var listIds = changes.Select(c => c.ListId).Distinct().ToList();
    var recordIds = changes.Where(c => c.RecordId != null).Select(c => c.RecordId!.Value).Distinct().ToList();
    var lists = await context.FavoriteLists
      .Where(l => l.ClientId == clientId && listIds.Contains(l.ListId))
      .ToDictionaryAsync(l => l.ListId)
      .ConfigureAwait(false);
    var entries = await context.FavoriteEntries
      .Where(e => e.ClientId == clientId && listIds.Contains(e.ListId) && recordIds.Contains(e.RecordId))
      .ToDictionaryAsync(e => (e.ListId, e.RecordId))
      .ConfigureAwait(false);

    var listCount = await context.FavoriteLists.CountAsync(l => l.ClientId == clientId).ConfigureAwait(false);
    var entryCount = await context.FavoriteEntries.CountAsync(e => e.ClientId == clientId).ConfigureAwait(false);
    var limitReached = false;

    // keys removed in this batch must be saved before they are added again, otherwise the change tracker reports a conflict.
    var removedLists = new HashSet<Guid>();
    var removedEntries = new HashSet<(Guid, Guid)>();
    async Task Save()
    {
      await context.SaveChangesAsync().ConfigureAwait(false);
      removedLists.Clear();
      removedEntries.Clear();
    }
    foreach (var change in changes)
    {
      var entryKey = (change.ListId, change.RecordId ?? Guid.Empty);
      switch (change.Type)
      {
        case FavoriteChangeType.UpsertList:
          if (lists.TryGetValue(change.ListId, out var list))
          {
            list.Name = change.Name!;
            break;
          }

          if (listCount >= FavoriteLimits.Lists)
          {
            limitReached = true;
            break;
          }

          if (removedLists.Contains(change.ListId))
          {
            await Save().ConfigureAwait(false);
          }

          listCount++;
          lists[change.ListId] = context.FavoriteLists.Add(new DBFavoriteList { ClientId = clientId, ListId = change.ListId, Name = change.Name! }).Entity;
          break;
        case FavoriteChangeType.DeleteList:
          if (lists.Remove(change.ListId, out var deleted))
          {
            // the entries of the list are counted in the database, so all earlier changes must be saved first.
            await Save().ConfigureAwait(false);
            entryCount -= await context.FavoriteEntries
              .CountAsync(e => e.ClientId == clientId && e.ListId == change.ListId)
              .ConfigureAwait(false);
            listCount--;
            context.FavoriteLists.Remove(deleted);
            removedLists.Add(change.ListId);
            foreach (var key in entries.Keys.Where(k => k.ListId == change.ListId).ToList())
            {
              entries.Remove(key);
              removedEntries.Add(key);
            }
          }

          break;
        case FavoriteChangeType.AddEntry:
          if (!lists.ContainsKey(change.ListId))
          {
            break;
          }

          if (entries.TryGetValue(entryKey, out var entry))
          {
            entry.Checksum = change.Checksum!;
            entry.Title = change.Title;
            break;
          }

          if (entryCount >= FavoriteLimits.Entries)
          {
            limitReached = true;
            break;
          }

          if (removedEntries.Contains(entryKey))
          {
            await Save().ConfigureAwait(false);
          }

          entryCount++;
          entries[entryKey] = context.FavoriteEntries.Add(new DBFavoriteEntry
          {
            ClientId = clientId,
            ListId = change.ListId,
            RecordId = entryKey.Item2,
            Checksum = change.Checksum!,
            Title = change.Title,
          }).Entity;
          break;
        case FavoriteChangeType.RemoveEntry:
          if (entries.Remove(entryKey, out var removed))
          {
            context.FavoriteEntries.Remove(removed);
            removedEntries.Add(entryKey);
            entryCount--;
          }

          break;
      }
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    scope.Complete();
    return limitReached;
  }

  public long TransferRevision(string clientId)
  {
    using var context = contextFactory();
    return context.FavoriteStates.Where(s => s.ClientId == clientId).Select(s => s.TransferRevision).FirstOrDefault();
  }

  public FavoriteLists Lists(string clientId, int skip, int take)
  {
    using var context = contextFactory();
    var query = context.FavoriteLists.Where(l => l.ClientId == clientId);
    return new FavoriteLists
    {
      TotalCount = query.Count(),
      Items = [.. query
        .OrderBy(l => l.Name)
        .ThenBy(l => l.ListId)
        .Skip(skip)
        .Take(take)
        .Select(l => new FavoriteList { Id = l.ListId, Name = l.Name })],
    };
  }

  public IList<(string Name, IList<FavoriteEntry> Entries)> Export(string clientId)
  {
    using var context = contextFactory();
    var entries = context.FavoriteEntries
      .Where(e => e.ClientId == clientId)
      .OrderBy(e => e.RecordId)
      .Select(e => new { e.ListId, Entry = new FavoriteEntry { RecordId = e.RecordId, Checksum = e.Checksum, Title = e.Title } })
      .AsEnumerable()
      .ToLookup(e => e.ListId, e => e.Entry);
    return [.. context.FavoriteLists
      .Where(l => l.ClientId == clientId)
      .OrderBy(l => l.Name)
      .ThenBy(l => l.ListId)
      .Select(l => new { l.ListId, l.Name })
      .AsEnumerable()
      .Select(l => (l.Name, (IList<FavoriteEntry>)[.. entries[l.ListId]]))];
  }

  public FavoriteEntries? Entries(string clientId, Guid listId, int skip, int take)
  {
    using var context = contextFactory();
    if (!context.FavoriteLists.Any(l => l.ClientId == clientId && l.ListId == listId))
    {
      return null;
    }

    var query = context.FavoriteEntries.Where(e => e.ClientId == clientId && e.ListId == listId);
    return new FavoriteEntries
    {
      TotalCount = query.Count(),
      Items = [.. query
        .OrderBy(e => e.RecordId)
        .Skip(skip)
        .Take(take)
        .Select(e => new FavoriteEntry { RecordId = e.RecordId, Checksum = e.Checksum, Title = e.Title })],
    };
  }

  public async Task DeleteAll(string clientId)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    await context.FavoriteEntries.Where(e => e.ClientId == clientId).ExecuteDeleteAsync().ConfigureAwait(false);
    await context.FavoriteLists.Where(l => l.ClientId == clientId).ExecuteDeleteAsync().ConfigureAwait(false);
    await context.FavoriteStates.Where(s => s.ClientId == clientId).ExecuteDeleteAsync().ConfigureAwait(false);
    scope.Complete();
  }

  public async Task<int> Transfer(string sourceClientId, string targetClientId)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var sources = await context.FavoriteLists
      .Where(l => l.ClientId == sourceClientId)
      .Select(l => new { l.ListId, l.Name })
      .ToListAsync()
      .ConfigureAwait(false);
    if (sources.Count == 0)
    {
      return 0;
    }

    var targets = (await context.FavoriteLists
      .Where(l => l.ClientId == targetClientId)
      .Select(l => new { l.ListId, l.Name })
      .ToListAsync()
      .ConfigureAwait(false))
      .GroupBy(l => l.Name)
      .ToDictionary(g => g.Key, g => g.First().ListId);
    var mapping = new List<(Guid Source, Guid Target)>();
    var freeLists = FavoriteLimits.Lists - targets.Count;
    foreach (var source in sources)
    {
      if (!targets.TryGetValue(source.Name, out var targetId))
      {
        if (freeLists-- <= 0)
        {
          continue;
        }

        targetId = Guid.NewGuid();
        targets[source.Name] = targetId;
        context.FavoriteLists.Add(new DBFavoriteList { ClientId = targetClientId, ListId = targetId, Name = source.Name });
      }

      mapping.Add((source.ListId, targetId));
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    var freeEntries = FavoriteLimits.Entries - await context.FavoriteEntries.CountAsync(e => e.ClientId == targetClientId).ConfigureAwait(false);
    foreach (var (source, target) in mapping)
    {
      if (freeEntries <= 0)
      {
        break;
      }

      var existing = await context.FavoriteEntries
        .Where(e => e.ClientId == targetClientId && e.ListId == target)
        .Select(e => e.RecordId)
        .ToHashSetAsync()
        .ConfigureAwait(false);
      var copies = (await context.FavoriteEntries
        .Where(e => e.ClientId == sourceClientId && e.ListId == source)
        .OrderBy(e => e.RecordId)
        .Select(e => new { e.RecordId, e.Checksum, e.Title })
        .ToListAsync()
        .ConfigureAwait(false))
        .Where(e => !existing.Contains(e.RecordId))
        .Take(freeEntries)
        .ToList();
      context.FavoriteEntries.AddRange(copies.Select(e => new DBFavoriteEntry
      {
        ClientId = targetClientId,
        ListId = target,
        RecordId = e.RecordId,
        Checksum = e.Checksum,
        Title = e.Title,
      }));
      freeEntries -= copies.Count;

      // lists with the same name share the target, so its entries must be saved before the next list is copied.
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    var state = await context.FavoriteStates.FirstOrDefaultAsync(s => s.ClientId == targetClientId).ConfigureAwait(false);
    if (state == null)
    {
      state = new DBFavoriteState { ClientId = targetClientId };
      context.FavoriteStates.Add(state);
    }

    state.TransferRevision++;
    await context.SaveChangesAsync().ConfigureAwait(false);
    scope.Complete();
    return sources.Count;
  }
}
