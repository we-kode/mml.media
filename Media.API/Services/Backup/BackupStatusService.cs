using Media.API.Contracts.Backup;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models.Backup;
using Media.Application.Types.Backup;
using System;
using System.Threading.Tasks;

namespace Media.API.Services.Backup;

/// <summary>
/// Combines the state of the backup folder with the waiting records.
/// </summary>
public class BackupStatusService(IBackupService backupService, IBackupRepository backupRepository)
{
  /// <summary>
  /// Returns the state of the backup.
  /// </summary>
  /// <param name="showsUsage">Whether the usage of the storage is returned.</param>
  public async Task<BackupStatusResponse> Status(bool showsUsage)
  {
    var status = await backupService.Status().ConfigureAwait(false);
    var settings = backupService.Settings();
    var isSetUp = backupService.ConnectedDrive != null && status.State != BackupTargetState.NotConfigured;
    var counts = isSetUp ? await backupRepository.Counts().ConfigureAwait(false) : new BackupCounts(0, 0, null);
    return new BackupStatusResponse
    {
      State = status.State,
      IsSetUp = isSetUp,
      TotalBytes = showsUsage ? status.TotalBytes : null,
      FreeBytes = showsUsage ? status.FreeBytes : null,
      UsesSession = settings.Rule.Uses(BackupPartType.Session),
      UsesSessionName = settings.Rule.Uses(BackupPartType.SessionName),
      Waiting = counts.Waiting,
      Problems = counts.Problems,
      IsDelayed = status.State != BackupTargetState.Connected && counts.WaitingSince < DateTime.UtcNow.AddDays(-1),
    };
  }
}
