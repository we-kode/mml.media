using Media.Application.Models.Sharing;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Sharing;

/// <summary>
/// Revokes share links of clients, which contain records their creator may not share anymore, and the links of deleted admins.
/// </summary>
public interface IShareLinkRevoker
{
  /// <summary>
  /// Deletes the active links of clients, which contain a record their creator may not share anymore. Links of clients whose rights can
  /// not be loaded are kept.
  /// </summary>
  /// <param name="clientId">Only the links of this client are checked, all links if it is null.</param>
  Task RevokeUnallowed(string? clientId = null);

  /// <summary>
  /// Deletes all links of an admin, if the admin does not exist anymore. They are kept, if this can not be checked.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  Task RevokeOfDeletedAdmin(long userId);

  /// <summary>
  /// Checks whether the creator of the link may still share all of its records, or still exists in case of an admin, and deletes the link otherwise.
  /// </summary>
  /// <param name="link">The link to be checked.</param>
  /// <param name="cached">True, to check against the cached groups of the creator first and against the current groups only if the cached groups do not allow the records.</param>
  /// <returns>True, if the link is kept.</returns>
  Task<bool> KeepIfAllowed(ShareLink link, bool cached = false);
}
