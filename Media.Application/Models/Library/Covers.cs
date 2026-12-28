using System.Collections.Generic;

namespace Media.Application.Models.Library;

/// <summary>
/// A chunk of covers of the cover library.
/// </summary>
public class Covers
{
  /// <summary>
  /// The total count of available covers.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// The loaded covers.
  /// </summary>
  public IList<Cover> Items { get; set; } = [];
}
