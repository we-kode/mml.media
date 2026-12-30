using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;

namespace Media.API.Authorization;

/// <summary>
/// Allows access to an endpoint, which clients and admins share, only to admins who currently have at least one of the given permissions.
/// Clients are not affected.
/// </summary>
/// <param name="anyOf">Permissions of which at least one is required.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireAdminPermissionAttribute(params string[] anyOf) : ActionFilterAttribute
{
  /// <summary>
  /// Permissions of which at least one is required.
  /// </summary>
  public string[] AnyOf { get; } = anyOf;

  /// <inheritdoc/>
  public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
  {
    var httpContext = context.HttpContext;
    if (httpContext.IsAdmin() && !await httpContext.HasPermission(httpContext.RequestServices.GetRequiredService<IAuthorizationClient>(), AnyOf).ConfigureAwait(false))
    {
      context.Result = new ForbidResult();
      return;
    }

    await next().ConfigureAwait(false);
  }
}
