using Media.DBContext;
using Media.DBContext.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Groups = Media.Application.Models.ClientAccess.Groups;

namespace Media.Infrastructure.Repositories.ClientAccess;

/// <summary>
/// Assigns records and livestreams to groups.
/// </summary>
internal static class GroupAssignment
{
  /// <summary>
  /// Replaces the assigned groups by the existing groups with the ids. The groups themselves are not changed.
  /// </summary>
  /// <param name="assigned">The assigned groups.</param>
  /// <param name="context">The context, which tracks the assigned groups.</param>
  /// <param name="groupIds">Ids of the new groups.</param>
  internal static void Replace(this ICollection<Group> assigned, ApplicationDBContext context, IEnumerable<Guid> groupIds)
  {
    var ids = groupIds.ToHashSet();
    foreach (var group in assigned.Where(g => !ids.Contains(g.GroupId)).ToList())
    {
      assigned.Remove(group);
    }

    ids.ExceptWith(assigned.Select(g => g.GroupId));
    foreach (var group in context.Groups.Where(g => ids.Contains(g.GroupId)))
    {
      assigned.Add(group);
    }
  }

  /// <summary>
  /// Returns the groups after a change of several items at once. Only groups shown to the admin before the change are removed or kept.
  /// </summary>
  /// <param name="assigned">The assigned groups of an item.</param>
  /// <param name="initGroups">Ids of the groups before the change.</param>
  /// <param name="groups">The groups after the change.</param>
  internal static List<Group> Merge(this IEnumerable<Group> assigned, List<Guid> initGroups, List<Group> groups) =>
    [.. assigned.Where(g => initGroups.Contains(g.GroupId) && !groups.Contains(g)).Union(groups)];

  /// <summary>
  /// Loads the groups with their number.
  /// </summary>
  /// <param name="query">The groups.</param>
  internal static Groups ToModel(this IQueryable<Group> query)
  {
    List<Application.Models.ClientAccess.Group> items = [.. query.Select(g => new Application.Models.ClientAccess.Group(g.GroupId, g.Name, g.IsDefault))];
    return new Groups { TotalCount = items.Count, Items = items };
  }
}
