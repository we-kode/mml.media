using System.Collections.Generic;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// A list of favorite entries.
/// </summary>
public class FavoriteEntries
{
  /// <summary>
  /// The total count of available entries.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// One chunk of loaded entries.
  /// </summary>
  public IList<FavoriteEntry> Items { get; set; } = [];
}
