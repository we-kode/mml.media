using Microsoft.AspNetCore.Authorization;

namespace Media.API.Authorization;

/// <summary>
/// Requires at least one of the given admin permissions.
/// </summary>
/// <param name="anyOf">Permissions of which at least one is required.</param>
public class PermissionRequirement(string[] anyOf) : IAuthorizationRequirement
{
  /// <summary>
  /// Permissions of which at least one is required.
  /// </summary>
  public string[] AnyOf { get; } = anyOf;
}
