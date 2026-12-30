using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;

namespace Media.Application.Models.Library;

/// <summary>
/// A cover of the cover library.
/// </summary>
public class Cover
{
  /// <summary>
  /// Id of the cover.
  /// </summary>
  public Guid CoverId { get; set; }

  /// <summary>
  /// Name of the file.
  /// </summary>
  public string FileName { get; set; } = string.Empty;

  /// <summary>
  /// Name of the cover or null, if it has none.
  /// </summary>
  public string? Name { get; set; }

  /// <summary>
  /// Album or title of a record with the cover, which describes a cover without name, or null.
  /// </summary>
  public string? Description { get; set; }

  /// <summary>
  /// Number of records with the cover.
  /// </summary>
  public int Records { get; set; }

  /// <summary>
  /// Genres the cover is the default of.
  /// </summary>
  public IList<Genre> Genres { get; set; } = [];

  /// <summary>
  /// Artists the cover is the default of.
  /// </summary>
  public IList<Artist> Artists { get; set; } = [];

  /// <summary>
  /// Albums the cover is the default of.
  /// </summary>
  public IList<Album> Albums { get; set; } = [];

  /// <summary>
  /// Whether the cover is neither used by a record nor a default and can be deleted.
  /// </summary>
  public bool IsDeletable => Records + Genres.Count + Artists.Count + Albums.Count == 0;
}
