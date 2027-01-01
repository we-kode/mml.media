using Media.API.Authorization;
using Media.API.Services.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Http;
using OpenIddict.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.API.Extensions;

/// <summary>
/// Contains extension methods for the <see cref="HttpContext"/>.
/// </summary>
public static class HttpContextExtensions
{
  /// <summary>
  /// Returns, if user contains admin claim.
  /// </summary>
  /// <param name="context"><see cref="HttpContext"/></param>
  /// <returns>True, if user has admin claim.</returns>
  public static bool IsAdmin(this HttpContext context)
  {
    return (context.User.GetClaim(Claims.Role) ?? "").Contains("Admin");
  }

  /// <summary>
  /// Returns all client groups contained in user claim.
  /// </summary>
  /// <param name="context"><see cref="HttpContext"/></param>
  /// <returns><see cref="IEnumerable{T}"/> of <see cref="Guid"/></returns>
  public static async Task<IList<Guid>> ClientGroups(this HttpContext context, IAuthorizationClient authorization)
  {
    if (context.IsAdmin())
    {
      return [];
    }

    var clientId = context.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(clientId))
    {
      return [];
    }

    return await authorization.GetGroups(clientId) ?? [];
  }

  /// <summary>
  /// Returns which records and livestreams the requester may access.
  /// </summary>
  /// <param name="context"><see cref="HttpContext"/></param>
  /// <param name="authorization">Client of the identity service.</param>
  /// <returns>The scope of the admin or client.</returns>
  public static async Task<ClientScope> ClientScope(this HttpContext context, IAuthorizationClient authorization) =>
    new(context.IsAdmin(), await context.ClientGroups(authorization));

  /// <summary>
  /// Loads the current permissions of the admin of the request. They are loaded once per request.
  /// </summary>
  /// <param name="context"><see cref="HttpContext"/></param>
  /// <param name="authorization">Client of the identity service.</param>
  /// <returns>The permissions, <see cref="AdminPermissions.None"/> for clients or if they could not be loaded.</returns>
  public static async Task<AdminPermissions> AdminPermissions(this HttpContext context, IAuthorizationClient authorization)
  {
    if (context.Items[nameof(AdminPermissions)] is AdminPermissions cached)
    {
      return cached;
    }

    var permissions = context.IsAdmin() && long.TryParse(context.User.GetClaim(Claims.Subject), out var userId)
      ? await authorization.GetAdminPermissions(userId, context.User.GetAuthorizationId()) ?? Authorization.AdminPermissions.None
      : Authorization.AdminPermissions.None;
    context.Items[nameof(AdminPermissions)] = permissions;
    return permissions;
  }

  /// <summary>
  /// Determines if the admin of the request currently has one of the given permissions.
  /// </summary>
  /// <param name="context"><see cref="HttpContext"/></param>
  /// <param name="authorization">Client of the identity service.</param>
  /// <param name="anyOf">Permissions of which at least one is required.</param>
  /// <returns>True, if the request is from an admin with one of the permissions.</returns>
  public static async Task<bool> HasPermission(this HttpContext context, IAuthorizationClient authorization, params string[] anyOf)
    => (await context.AdminPermissions(authorization)).HasAny(anyOf);

  /// <summary>
  /// Returns the token of the authorization header.
  /// </summary>
  /// <param name="request">The request.</param>
  /// <returns>The token or null, if the header contains no bearer token.</returns>
  public static string? BearerToken(this HttpRequest request)
  {
    var header = request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
  }
}
