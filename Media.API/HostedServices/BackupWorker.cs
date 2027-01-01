using Media.Application.Contracts.Services.Backup;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Writes new and changed records to the backup folder.
/// </summary>
internal class BackupWorker(IBackupProcessor processor, ILogger<BackupWorker> logger) : PeriodicWorker(TimeSpan.FromSeconds(30), logger)
{
  protected override bool RunsOnStartup => false;

  protected override Task Work(DateTime nowUtc, CancellationToken stoppingToken) => processor.ProcessDue(nowUtc, stoppingToken);
}
