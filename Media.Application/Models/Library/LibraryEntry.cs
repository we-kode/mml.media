using Media.Application.Models.Recordings;
using Media.Application.Models.Sharing;
using System;

namespace Media.Application.Models.Library;

/// <summary>
/// A genre, artist or album of the library with the number of its usages.
/// </summary>
public class LibraryEntry
{
  /// <summary>
  /// Id of the entry.
  /// </summary>
  public Guid Id { get; set; }

  /// <summary>
  /// Name of the entry.
  /// </summary>
  public string Name { get; set; } = string.Empty;

  /// <summary>
  /// Number of records with the entry.
  /// </summary>
  public int Records { get; set; }

  /// <summary>
  /// Number of share rules with the entry.
  /// </summary>
  public int ShareRules { get; set; }

  /// <summary>
  /// Number of synchronization rules with the entry.
  /// </summary>
  public int SyncRules { get; set; }

  /// <summary>
  /// Number of covers, which are the default of the entry.
  /// </summary>
  public int Covers { get; set; }

  /// <summary>
  /// Whether the AI processing of a genre is configured.
  /// </summary>
  public bool Ai { get; set; }

  /// <summary>
  /// The compression rate of a genre or null.
  /// </summary>
  public int? Bitrate { get; set; }

  /// <summary>
  /// Whether the validation of uploads accepts the entry.
  /// </summary>
  public bool UploadValidation { get; set; }

  /// <summary>
  /// Whether the entry is not used and can be deleted.
  /// </summary>
  public bool IsDeletable => Records + ShareRules + SyncRules + Covers == 0 && !Ai && Bitrate == null && !UploadValidation;
}
