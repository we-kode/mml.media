using System;

namespace Media.Application.Models.Backup;

/// <summary>
/// Record, whose file in the backup folder is missing or has old metadata.
/// </summary>
public class BackupJob
{
  /// <summary>
  /// Id of the record.
  /// </summary>
  public Guid RecordId { get; init; }

  /// <summary>
  /// Fingerprint of the current metadata.
  /// </summary>
  public string Fingerprint { get; init; } = string.Empty;

  /// <summary>
  /// Fingerprint of the metadata written last or null, if the file is not created yet.
  /// </summary>
  public string? WrittenFingerprint { get; init; }

  /// <summary>
  /// Path of the file or null, if it is not determined yet.
  /// </summary>
  public string? Path { get; init; }

  /// <summary>
  /// Number of the session or null.
  /// </summary>
  public int? Session { get; init; }

  /// <summary>
  /// Name of the session or null.
  /// </summary>
  public string? SessionName { get; init; }

  /// <summary>
  /// Name of the uploaded file without extension or null.
  /// </summary>
  public string? FileName { get; init; }

  /// <summary>
  /// The file, when it was written last, or null, if any file at the path is accepted.
  /// </summary>
  public BackupFile? Written { get; init; }

  /// <summary>
  /// Whether the file is moved to the path of the current rule.
  /// </summary>
  public bool Rename { get; init; }

  /// <summary>
  /// Number of failed attempts.
  /// </summary>
  public int Attempts { get; init; }

  /// <summary>
  /// Date when the backup was requested.
  /// </summary>
  public DateTime CreatedAt { get; init; }

  /// <summary>
  /// Whether the title was taken from the file name and may be replaced by a generated one.
  /// </summary>
  public bool TitleFromFileName { get; init; }
}
