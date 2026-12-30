using Media.DBContext;
using Media.DBContext.Models;
using System;
using System.Collections.Generic;
using System.Linq;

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
}
