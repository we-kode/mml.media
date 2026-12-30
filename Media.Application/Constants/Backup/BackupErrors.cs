namespace Media.Application.Constants.Backup;

/// <summary>
/// Codes of the reasons, why a file could not be backed up.
/// </summary>
public static class BackupErrors
{
  /// <summary>The backup folder has no free space.</summary>
  public const string DiskFull = "DISK_FULL";

  /// <summary>The service may not write in the backup folder.</summary>
  public const string AccessDenied = "ACCESS_DENIED";

  /// <summary>The backup folder does not answer.</summary>
  public const string Unreachable = "UNREACHABLE";

  /// <summary>The audio file of the record is missing in the library.</summary>
  public const string SourceMissing = "SOURCE_MISSING";

  /// <summary>Any other error, which is written to the log.</summary>
  public const string Failed = "FAILED";
}
