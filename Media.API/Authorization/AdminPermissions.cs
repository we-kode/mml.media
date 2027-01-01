using System.Collections.Generic;
using System.Linq;

namespace Media.API.Authorization;

/// <summary>
/// The effective permissions of one admin as provided by the identity service.
/// </summary>
/// <param name="permissions">Granted permissions. Contains the full access value if any role has full access.</param>
/// <param name="isSuperadmin">Determines if the admin has the superadmin role.</param>
public class AdminPermissions(IReadOnlyCollection<string> permissions, bool isSuperadmin)
{
  /// <summary>
  /// Permissions of an unknown admin or of an admin whose permissions could not be loaded.
  /// </summary>
  public static readonly AdminPermissions None = new([], false);

  /// <summary>
  /// Granted permissions.
  /// </summary>
  public IReadOnlyCollection<string> Permissions { get; } = permissions;

  /// <summary>
  /// Determines if the admin has the superadmin role.
  /// </summary>
  public bool IsSuperadmin { get; } = isSuperadmin;

  /// <summary>
  /// Determines if one of the given permissions is granted.
  /// </summary>
  /// <param name="anyOf">Permissions of which at least one is required.</param>
  /// <returns>True, if full access or one of the permissions is granted.</returns>
  public bool HasAny(params string[] anyOf)
    => Permissions.Contains(Application.Constants.Permissions.FullAccess) || anyOf.Any(Permissions.Contains);
}
