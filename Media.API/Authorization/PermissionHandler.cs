using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;

namespace Media.API.Authorization;

/// <summary>
/// Grants a <see cref="PermissionRequirement"/> if the admin currently has one of the required permissions.
/// </summary>
public class PermissionHandler(IAuthorizationClient authClient) : AuthorizationHandler<PermissionRequirement>
{
  /// <inheritdoc/>
  protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
  {
    if (context.Resource is HttpContext httpContext && await httpContext.HasPermission(authClient, requirement.AnyOf).ConfigureAwait(false))
    {
      context.Succeed(requirement);
    }
  }
}
