namespace Media.Application.Types.ClientAccess;

/// <summary>
/// Kinds of changes of favorites.
/// </summary>
public enum FavoriteChangeType
{
  /// <summary>
  /// Creates a list or renames it.
  /// </summary>
  UpsertList = 1,

  /// <summary>
  /// Deletes a list with its entries.
  /// </summary>
  DeleteList = 2,

  /// <summary>
  /// Adds a record to a list.
  /// </summary>
  AddEntry = 3,

  /// <summary>
  /// Removes a record from a list.
  /// </summary>
  RemoveEntry = 4,
}
