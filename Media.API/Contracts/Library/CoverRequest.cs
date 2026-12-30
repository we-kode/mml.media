using Media.Application.Models.Library;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Library;

/// <summary>
/// Request to add or change a cover of the cover library.
/// </summary>
public class CoverRequest
{
  /// <summary>
  /// Name of the cover or null.
  /// </summary>
  [MaxLength(1000)]
  public string? Name { get; set; }

  /// <summary>
  /// The image as JPEG or PNG. Empty keeps the image of an existing cover.
  /// </summary>
  public byte[]? Data { get; set; }

  /// <summary>
  /// Ids of the genres the cover is the default of.
  /// </summary>
  public IList<Guid> Genres { get; set; } = [];

  /// <summary>
  /// Ids of the artists the cover is the default of.
  /// </summary>
  public IList<Guid> Artists { get; set; } = [];

  /// <summary>
  /// Ids of the albums the cover is the default of.
  /// </summary>
  public IList<Guid> Albums { get; set; } = [];

  /// <summary>
  /// Returns the new values of the cover without its image.
  /// </summary>
  public CoverChange ToChange() => new(Name, Genres, Artists, Albums);
}
