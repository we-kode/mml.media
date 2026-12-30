using System;
using System.Collections.Generic;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// Which records and livestreams the requester may access: admins all, clients only those in their groups.
/// </summary>
/// <param name="IsAdmin">Whether the requester is an admin.</param>
/// <param name="Groups">The groups of the client, empty for admins.</param>
public record ClientScope(bool IsAdmin, IList<Guid> Groups)
{
  /// <summary>
  /// Whether only items in the <see cref="Groups"/> are accessible.
  /// </summary>
  public bool FilterByGroups => !IsAdmin;
}
