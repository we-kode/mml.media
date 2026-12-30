namespace Media.Application.Types.Backup;

/// <summary>
/// States of the file of a record in the backup folder.
/// </summary>
public enum BackupFileState
{
  /// <summary>
  /// The file follows the changes of the record.
  /// </summary>
  Linked = 0,

  /// <summary>
  /// The file was changed by someone else, so it is not written anymore.
  /// </summary>
  Changed = 1,

  /// <summary>
  /// The file was deleted or moved by someone else.
  /// </summary>
  Missing = 2,
}
