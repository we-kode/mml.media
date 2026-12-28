using System.Collections.Generic;

namespace Media.Application.Models.Library;

/// <summary>
/// A chunk of genres, artists or albums of the library.
/// </summary>
public class LibraryEntries
{
  /// <summary>
  /// The total count of available entries.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// The loaded entries.
  /// </summary>
  public IList<LibraryEntry> Items { get; set; } = [];
}
