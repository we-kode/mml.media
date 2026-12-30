using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;

namespace Media.API.Authorization;

/// <summary>
/// Allows access to data, which does not depend on groups, only to clients approved by an admin. Admins are not affected.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireApprovalAttribute : ActionFilterAttribute
{
  /// <inheritdoc/>
  public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
  {
    var httpContext = context.HttpContext;
    if (!httpContext.IsAdmin())
    {
      var clientId = httpContext.User.FindFirst("sub")?.Value ?? string.Empty;
      var access = await httpContext.RequestServices.GetRequiredService<IAuthorizationClient>().GetAccess(clientId).ConfigureAwait(false);
      if (access is not { IsApproved: true })
      {
        // apps repeat the request later after both answers
        context.Result = access == null ? new StatusCodeResult(StatusCodes.Status503ServiceUnavailable) : new ForbidResult();
        return;
      }
    }

    await next().ConfigureAwait(false);
  }
}
