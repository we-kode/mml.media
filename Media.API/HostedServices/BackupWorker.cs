using Media.API.Middleware;
using Media.Application.Contracts.Services.Backup;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Writes new and changed records to the backup folder.
/// </summary>
internal class BackupWorker(IBackupProcessor processor, ILogger<BackupWorker> logger) : BackgroundService
{
  private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(Interval);
    while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
    {
      try
      {
        await processor.ProcessDue(DateTime.UtcNow, stoppingToken).ConfigureAwait(false);
      }
      catch (Exception e) when (TransientFailureHandler.IsTransient(e))
      {
        logger.LogWarning("Backup paused, because a service is temporarily unavailable: {Error}", e.GetBaseException().Message);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        logger.LogError(e, "Backup failed.");
      }
    }
  }
}
