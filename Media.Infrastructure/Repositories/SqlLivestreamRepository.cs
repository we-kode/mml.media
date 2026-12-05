using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Media.Application.Extensions;
using Media.Application.Models.Options;
using Media.Application.Types;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Transactions;

namespace Media.Infrastructure.Repositories;

public class SqlLivestreamRepository(Func<ApplicationDBContext> contextFactory, IGroupRepository groupRepository) : ILivestreamRepository
{
  private readonly Func<ApplicationDBContext> _contextFactory = contextFactory;
  private readonly IGroupRepository _groupRepository = groupRepository;
  private static readonly JsonSerializerOptions SourceJson = new(JsonSerializerDefaults.Web);

  public void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = _contextFactory();
    var rAssing = context.Livestreams
      .Include(app => app.Groups)
      .Where(rec => items.Contains(rec.RecordId)).ToList();
    var gAssign = context.Groups
     .Where(g => groups.Contains(g.GroupId));
    foreach (var record in rAssing)
    {
      record.Groups = [.. record.Groups.Where(rg => initGroups.Contains(rg.GroupId) && !groups.Contains(rg.GroupId)).Union(gAssign)];
    }
    context.SaveChanges();
    scope.Complete();
  }

  public async Task Delete(Guid id)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = _contextFactory();

    var item = context.Livestreams.FirstOrDefault(stream => stream.RecordId == id);
    if (item != null)
    {
      context.Remove(item);
      await context.SaveChangesAsync().ConfigureAwait(false);
    }
    scope.Complete();
  }

  public bool Exists(Guid id)
  {
    using var context = _contextFactory();
    var item = context.Livestreams.FirstOrDefault(stream => stream.RecordId == id);
    return item != null;
  }

  public Groups GetAssignedGroups(List<Guid> items)
  {
    using var context = _contextFactory();
    var groups = context.Groups
      .Where(g => g.Livestreams.Any(c => items.Contains(c.RecordId)));

    var count = groups.Count();

    return new Groups
    {
      TotalCount = count,
      Items = [.. groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault))],
    };
  }

  public bool IsInGroup(Guid id, IList<Guid> clientGroups)
  {
    using var context = _contextFactory();
    return context.Livestreams.Any(stream => stream.RecordId == id && stream.Groups.Any(g => clientGroups.Contains(g.GroupId)));
  }

  public async Task<IList<Guid>> InGroups(IEnumerable<Guid> ids, IList<Guid> clientGroups)
  {
    using var context = _contextFactory();
    var streamIds = ids.Distinct().ToList();
    return await context.Livestreams
      .Where(stream => streamIds.Contains(stream.RecordId) && stream.Groups.Any(g => clientGroups.Contains(g.GroupId)))
      .Select(stream => stream.RecordId)
      .ToListAsync()
      .ConfigureAwait(false);
  }

  public Livestreams List(string? filter, bool filterByGroups, IList<Guid> clientGroups, int skip, int take)
  {
    using var context = _contextFactory();
    var query = context.Livestreams
      .Include(stream => stream.Groups)
      .Where(ar => string.IsNullOrEmpty(filter) || EF.Functions.ILike(ar.Title, $"%{filter}%"));

    if (filterByGroups)
    {
      query = query.Where(elem => elem.Groups.Any(g => clientGroups.Contains(g.GroupId)));
    }

    var count = query.Count();
    var page = query
      .OrderBy(elem => elem.Title)
      .Skip(skip)
      .Take(take);
    var items = filterByGroups
      ? [.. page.Select(elem => new Livestream { RecordId = elem.RecordId, Title = elem.Title, Kind = (LivestreamKind)elem.Kind })]
      : page.Select(elem => new Livestream { RecordId = elem.RecordId, Title = elem.Title, Kind = (LivestreamKind)elem.Kind, Groups = elem.Groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault)).ToList() }).ToList();

    return new Livestreams
    {
      TotalCount = count,
      Items = items
    };
  }

  public LivestreamSettings Load(Guid id)
  {
    using var context = _contextFactory();
    return Map(context.Livestreams.Include(stream => stream.Groups).First(stream => stream.RecordId == id));
  }

  public IList<LivestreamSettings> LoadAll()
  {
    using var context = _contextFactory();
    return [.. context.Livestreams.Include(stream => stream.Groups).AsEnumerable().Select(Map)];
  }

  public string? LoadPushSecretHash(Guid id)
  {
    using var context = _contextFactory();
    return context.Livestreams.Where(stream => stream.RecordId == id).Select(stream => stream.PushSecretHash).FirstOrDefault();
  }

  private static LivestreamSettings Map(DBContext.Models.Livestream item)
  {
    return new LivestreamSettings
    {
      Groups = [.. item.Groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault))],
      RecordId = item.RecordId,
      Title = item.Title,
      SourceType = (LivestreamSourceType)item.SourceType,
      Source = JsonSerializer.Deserialize<LivestreamSource>(item.Source, SourceJson) ?? new(),
      HasSecret = item.ProtectedSecret != null,
      HasPushSecret = item.PushSecretHash != null,
      Enabled = item.Enabled,
      Kind = (LivestreamKind)item.Kind,
      Migrated = item.Migrated,
    };
  }

  public string? LoadProtectedSecret(Guid id)
  {
    using var context = _contextFactory();
    return context.Livestreams.Where(stream => stream.RecordId == id).Select(stream => stream.ProtectedSecret).FirstOrDefault();
  }

  public async Task SetEnabled(Guid id, bool enabled)
  {
    using var context = _contextFactory();
    await context.Livestreams.Where(stream => stream.RecordId == id).ExecuteUpdateAsync(s => s.SetProperty(stream => stream.Enabled, enabled)).ConfigureAwait(false);
  }

  public async Task SetPushSecretHash(Guid id, string? hash)
  {
    using var context = _contextFactory();
    await context.Livestreams.Where(stream => stream.RecordId == id).ExecuteUpdateAsync(s => s.SetProperty(stream => stream.PushSecretHash, hash)).ConfigureAwait(false);
  }

  public async Task Update(LivestreamSettings value, string? protectedSecret)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = _contextFactory();
    var item = context.Livestreams
      .Include(rec => rec.Groups)
      .FirstOrDefault(stream => stream.RecordId == value.RecordId);
    if (item == null)
    {
      item = new DBContext.Models.Livestream();
      context.Livestreams.Add(item);
    }

    item.RecordId = value.RecordId;
    item.Title = value.Title;
    item.SourceType = (int)value.SourceType;
    item.Source = JsonSerializer.Serialize(value.Source, SourceJson);
    item.ProtectedSecret = protectedSecret;
    item.PushSecretHash = value.SourceType.IsPush() ? item.PushSecretHash : null;
    item.Enabled = value.Enabled;
    item.Kind = (int)value.Kind;
    item.Migrated = value.Migrated;

    await context.SaveChangesAsync().ConfigureAwait(false);

    // update groups
    var addedGroups = value.Groups
       .Where(g => _groupRepository.GroupExists(g.Id).GetAwaiter().GetResult())
       .Where(g => !item.Groups.Any(rg => rg.GroupId == g.Id))
       .Select(g => new DBContext.Models.Group
       {
         GroupId = g.Id,
         Name = g.Name,
         IsDefault = g.IsDefault
       })
       .ToArray();

    var deletedGroups = item.Groups
      .Where(g => !value.Groups.Any(rg => rg.Id == g.GroupId))
      .ToArray();

    foreach (var addedGroup in addedGroups)
    {
      item.Groups.Add(addedGroup);
    }

    foreach (var deletedGroup in deletedGroups)
    {
      item.Groups.Remove(deletedGroup);
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    scope.Complete();
  }
}
