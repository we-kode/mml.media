namespace Media.Application.Types.Backup;

/// <summary>
/// States of the backup of a record.
/// </summary>
public enum RecordBackupState
{
  /// <summary>
  /// The record is not backed up.
  /// </summary>
  None = 0,

  /// <summary>
  /// The file has the current metadata of the record.
  /// </summary>
  Saved = 1,

  /// <summary>
  /// The file is written soon.
  /// </summary>
  Waiting = 2,

  /// <summary>
  /// The file was changed or deleted by someone else or could not be written several times.
  /// </summary>
  Problem = 3,
}
