using Media.Application.Models.ClientAccess;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.ClientAccess;

/// <summary>
/// Stores the favorite lists of clients, which mirror the lists saved on their devices.
/// </summary>
public interface IFavoriteRepository
{
  /// <summary>
  /// Applies changes of the favorites of a client in the given order within one transaction. Entries of unknown lists are ignored.
  /// New lists and entries beyond the limits of a client are ignored, removals are always applied.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="changes">Valid changes to be applied.</param>
  /// <returns>True, if a list or entry was ignored, because the client reached a limit.</returns>
  Task<bool> Apply(string clientId, IList<FavoriteChange> changes);

  /// <summary>
  /// Returns the revision, which is increased whenever favorites are transferred to the client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  long TransferRevision(string clientId);

  /// <summary>
  /// Loads a chunk of the lists of a client ordered by name.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk to be loaded.</param>
  FavoriteLists Lists(string clientId, int skip, int take);

  /// <summary>
  /// Loads all lists of a client with their entries, ordered by name.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  IList<(string Name, IList<FavoriteEntry> Entries)> Export(string clientId);

  /// <summary>
  /// Loads a chunk of the entries of a list.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="listId">Id of the list.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk to be loaded.</param>
  /// <returns>The entries or null, if the client has no such list.</returns>
  FavoriteEntries? Entries(string clientId, Guid listId, int skip, int take);

  /// <summary>
  /// Deletes all favorites of a client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  Task DeleteAll(string clientId);

  /// <summary>
  /// Copies the favorites of one client to another client. Lists with the same name are merged, and the transfer revision of the target is
  /// increased, if anything was copied. Lists and entries beyond the limits of the target are not copied.
  /// </summary>
  /// <param name="sourceClientId">Id of the client, whose favorites are copied.</param>
  /// <param name="targetClientId">Id of the client, who receives the favorites.</param>
  /// <returns>Number of copied lists.</returns>
  Task<int> Transfer(string sourceClientId, string targetClientId);
}
