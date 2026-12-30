using Media.API.Authorization;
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
  /// Loads the current permissions of an admin. They are cached until the identity service reports a change, at most one minute.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <returns>The permissions or null, if the identity service answered with an error.</returns>
  public Task<AdminPermissions?> GetAdminPermissions(long userId);
}
