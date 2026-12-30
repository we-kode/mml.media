using Media.Application.Types.Backup;

namespace Media.API.Contracts.Backup;

/// <summary>
/// State of the backup and what is asked for new uploads.
/// </summary>
public class BackupStatusResponse
{
  /// <summary>
  /// State of the backup folder.
  /// </summary>
  public BackupTargetState State { get; init; }

  /// <summary>
  /// Whether a folder was connected, so uploads can be backed up, even if it is not available at the moment.
  /// </summary>
  public bool IsSetUp { get; init; }

  /// <summary>
  /// Size of the storage in bytes or null, if it is unknown or the admin may not change the backup settings.
  /// </summary>
  public long? TotalBytes { get; init; }

  /// <summary>
  /// Free space in bytes or null, if it is unknown or the admin may not change the backup settings.
  /// </summary>
  public long? FreeBytes { get; init; }

  /// <summary>
  /// Whether the names contain the number of the session.
  /// </summary>
  public bool UsesSession { get; init; }

  /// <summary>
  /// Whether the names contain the name of the session.
  /// </summary>
  public bool UsesSessionName { get; init; }

  /// <summary>
  /// Number of records waiting for the backup.
  /// </summary>
  public int Waiting { get; init; }

  /// <summary>
  /// Number of records, whose backup needs attention.
  /// </summary>
  public int Problems { get; init; }

  /// <summary>
  /// Whether new records wait for more than a day, because the backup folder is not available.
  /// </summary>
  public bool IsDelayed { get; init; }
}
