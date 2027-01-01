using Media.Application.Types.ClientAccess;
using System;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// One change of the favorites of a client. Applying a change twice has the same result as applying it once.
/// </summary>
public class FavoriteChange
{
  /// <summary>
  /// Kind of the change.
  /// </summary>
  public FavoriteChangeType Type { get; set; }

  /// <summary>
  /// Id of the changed list.
  /// </summary>
  public Guid ListId { get; set; }

  /// <summary>
  /// Name of the list. Required to create or rename a list.
  /// </summary>
  public string? Name { get; set; }

  /// <summary>
  /// Id of the record. Required to add or remove an entry.
  /// </summary>
  public Guid? RecordId { get; set; }

  /// <summary>
  /// Checksum of the record. Required to add an entry.
  /// </summary>
  public string? Checksum { get; set; }

  /// <summary>
  /// Title of the record.
  /// </summary>
  public string? Title { get; set; }
}
