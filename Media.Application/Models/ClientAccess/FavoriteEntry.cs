using System;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// A record in a favorite list.
/// </summary>
public class FavoriteEntry
{
  /// <summary>
  /// Id of the record.
  /// </summary>
  public Guid RecordId { get; set; }

  /// <summary>
  /// Checksum of the record file.
  /// </summary>
  public string Checksum { get; set; } = string.Empty;

  /// <summary>
  /// Title of the record.
  /// </summary>
  public string? Title { get; set; }
}
