namespace Media.Application.Types.Backup;

/// <summary>
/// States of the backup folder.
/// </summary>
public enum BackupTargetState
{
  /// <summary>
  /// No backup folder is mounted.
  /// </summary>
  NotConfigured = 0,

  /// <summary>
  /// The folder is mounted, but not connected by an admin yet.
  /// </summary>
  NotConnected = 1,

  /// <summary>
  /// The folder can be used.
  /// </summary>
  Connected = 2,

  /// <summary>
  /// The folder does not answer.
  /// </summary>
  Unreachable = 3,

  /// <summary>
  /// Another drive than the connected one is mounted, e.g. because the network drive is not mounted on the host.
  /// </summary>
  OtherFolder = 4,

  /// <summary>
  /// The service may not read or write in the folder.
  /// </summary>
  AccessDenied = 5,

  /// <summary>
  /// The folder has no free space.
  /// </summary>
  DiskFull = 6,
}
