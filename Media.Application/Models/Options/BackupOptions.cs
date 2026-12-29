using System;

namespace Media.Application.Models.Options;

/// <summary>
/// Options of the backup of records, which are configured in the section <c>Backup</c> of the appsettings.
/// </summary>
public class BackupOptions
{
  /// <summary>
  /// Name of the section in the appsettings.
  /// </summary>
  public const string Section = "Backup";

  /// <summary>
  /// Folder the backup folder of the host is mounted to. The backup is not offered, if it is no folder.
  /// </summary>
  public string Path { get; set; } = "/backup";

  /// <summary>
  /// Time after which the folder counts as not reachable, e.g. because a network drive does not answer.
  /// </summary>
  public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
