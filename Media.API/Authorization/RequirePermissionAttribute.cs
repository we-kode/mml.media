using Microsoft.AspNetCore.Authorization;
using OpenIddict.Validation.AspNetCore;
using System.Collections.Generic;

namespace Media.API.Authorization;

/// <summary>
/// Allows access only to admins who currently have at least one of the given permissions.
/// </summary>
public class RequirePermissionAttribute : AuthorizeAttribute, IAuthorizationRequirementData
{
  /// <summary>
  /// Creates the attribute.
  /// </summary>
  /// <param name="anyOf">Permissions of which at least one is required.</param>
  public RequirePermissionAttribute(params string[] anyOf) : base(Application.Constants.Roles.Admin)
  {
    AnyOf = anyOf;
    AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
  }

  /// <summary>
  /// Permissions of which at least one is required.
  /// </summary>
  public string[] AnyOf { get; }

  /// <inheritdoc/>
  public IEnumerable<IAuthorizationRequirement> GetRequirements()
  {
    yield return new PermissionRequirement(AnyOf);
  }
}
