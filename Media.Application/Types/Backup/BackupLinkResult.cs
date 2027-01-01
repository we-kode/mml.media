namespace Media.Application.Types.Backup;

/// <summary>
/// Results of a change of the backup of a record.
/// </summary>
public enum BackupLinkResult
{
  /// <summary>
  /// The change was saved.
  /// </summary>
  Saved = 0,

  /// <summary>
  /// The record, its backup or the file does not exist.
  /// </summary>
  NotFound = 1,

  /// <summary>
  /// The path is not allowed.
  /// </summary>
  InvalidPath = 2,

  /// <summary>
  /// The record is backed up already or the path is used.
  /// </summary>
  Conflict = 3,
}
