using Media.Application.Types.Backup;
using System;

namespace Media.Application.Models.Backup;

/// <summary>
/// Link of a record to its file in the backup folder.
/// </summary>
public class BackupLink
{
  /// <summary>
  /// Path of the file or null, if it is not determined yet.
  /// </summary>
  public string? Path { get; init; }

  /// <summary>
  /// State of the backup.
  /// </summary>
  public RecordBackupState State { get; init; }

  /// <summary>
  /// State of the file.
  /// </summary>
  public BackupFileState FileState { get; init; }

  /// <summary>
  /// Code of the last error, see <see cref="Constants.Backup.BackupErrors"/>, or null.
  /// </summary>
  public string? Error { get; init; }

  /// <summary>
  /// Date, when the file was written last, or null.
  /// </summary>
  public DateTime? WrittenAt { get; init; }

  /// <summary>
  /// Date of the next attempt.
  /// </summary>
  public DateTime NextAttemptAt { get; init; }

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
}
