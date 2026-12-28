using System;

namespace Media.Application.Models.Library;

/// <summary>
/// Restricts a list of rules to those with a genre, artist or album as criterion.
/// </summary>
public class LibraryReference
{
  /// <summary>
  /// Id of the genre or null.
  /// </summary>
  public Guid? Genre { get; set; }

  /// <summary>
  /// Id of the artist or null.
  /// </summary>
  public Guid? Artist { get; set; }

  /// <summary>
  /// Id of the album or null.
  /// </summary>
  public Guid? Album { get; set; }
}
