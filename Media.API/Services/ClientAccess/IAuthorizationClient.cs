using Media.API.Authorization;
using Media.Application.Models.ClientAccess;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Services.ClientAccess;

public interface IAuthorizationClient
{

  /// <summary>
  /// Get groups for one app client.
  /// </summary>
  /// <param name="clientId">the id of client to load the groups for.</param>
  /// <param name="cached">False, to load the current groups from the identity service instead of the cached groups.</param>
  /// <returns>List of group ids, an empty list for unknown clients or null, if the identity service answered with an error.</returns>
  public Task<List<Guid>?> GetGroups(string clientId, bool cached = true);

  /// <summary>
  /// Checks whether an app client is registered.
  /// </summary>
  /// <param name="clientId">The id of the client.</param>
  /// <returns>True, if the client exists, false if it is unknown or null, if the identity service answered with an error.</returns>
  public Task<bool?> Exists(string clientId);

  /// <summary>
  /// Loads what a client may access. The state of an approved client is cached until the identity service reports a change, at most 5 minutes.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="cached">False to ignore the cached state.</param>
  /// <returns>The state or null, if the identity service answered with an error.</returns>
  public Task<ClientAccessState?> GetAccess(string clientId, bool cached = true);

  /// <summary>
  /// Loads the current permissions of an admin. They are cached until the identity service reports a change, at most one minute.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <param name="sessionId">Id of the session of the request, whose end withdraws all permissions, or null, if it is not known.</param>
  /// <returns>The permissions or null, if the identity service answered with an error.</returns>
  public Task<AdminPermissions?> GetAdminPermissions(long userId, string? sessionId = null);

  /// <summary>
  /// Checks whether an admin still exists.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <returns>Null, if it could not be checked.</returns>
  public Task<bool?> AdminExists(long userId);
}
