using System.Collections.Generic;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// A list of favorite lists.
/// </summary>
public class FavoriteLists
{
  /// <summary>
  /// The total count of available lists.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// One chunk of loaded lists.
  /// </summary>
  public IList<FavoriteList> Items { get; set; } = [];
}
