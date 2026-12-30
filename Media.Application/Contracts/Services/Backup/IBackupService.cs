using Media.Application.Models;
using Media.Application.Models.Backup;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Backup;

/// <summary>
/// Manages the backup of records.
/// </summary>
public interface IBackupService
{
  /// <summary>
  /// The connected drive or null, if no backup folder is connected.
  /// </summary>
  string? ConnectedDrive { get; }

  /// <summary>
  /// Returns the status of the backup folder.
  /// </summary>
  Task<BackupTargetStatus> Status();

  /// <summary>
  /// Connects the mounted folder and checks that files can be written.
  /// </summary>
  /// <param name="replace">Whether another folder than the connected one is accepted.</param>
  /// <returns>The status of the folder.</returns>
  Task<BackupTargetStatus> Connect(bool replace);

  /// <summary>
  /// Stops the backup. Files and links are kept, so it goes on after the folder is connected again.
  /// </summary>
  void Disconnect();

  /// <summary>
  /// Returns the settings.
  /// </summary>
  BackupSettings Settings();

  /// <summary>
  /// Saves the settings. The rule only applies to files created afterwards.
  /// </summary>
  /// <param name="settings">The settings.</param>
  /// <returns>False, if the rule is not valid and nothing is saved.</returns>
  bool Save(BackupSettings settings);
}
