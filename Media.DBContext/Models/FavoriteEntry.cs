using System;
using Media.DBContext.Constants;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Represents a record in a favorite list. The record is referenced without foreign key, because the device keeps records which are
/// deleted on the server.
/// </summary>
[Table("favorite_entries")]
public class FavoriteEntry
{
  /// <summary>
  /// Id of the client, which owns the list.
  /// </summary>
  [Required]
  public string ClientId { get; set; } = null!;

  /// <summary>
  /// Id of the list.
  /// </summary>
  public Guid ListId { get; set; }

  /// <summary>
  /// Id of the record.
  /// </summary>
  public Guid RecordId { get; set; }

  /// <summary>
  /// Checksum of the record file, used to find the record again after it was uploaded anew.
  /// </summary>
  [Required]
  [MaxLength(FavoriteLimits.Checksum)]
  public string Checksum { get; set; } = string.Empty;

  /// <summary>
  /// Title of the record, used to name records which are not available anymore.
  /// </summary>
  [MaxLength(FavoriteLimits.Title)]
  public string? Title { get; set; }

  /// <summary>
  /// The list of the entry.
  /// </summary>
  public FavoriteList List { get; set; } = null!;
}
