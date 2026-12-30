using Media.API.Middleware;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Runs its work on startup and then in an interval. A failure is logged and the work is repeated with the next interval.
/// </summary>
/// <param name="interval">Time between two runs.</param>
/// <param name="logger">Logger of the failures.</param>
public abstract class PeriodicWorker(TimeSpan interval, ILogger logger) : BackgroundService
{
  /// <summary>
  /// Whether the work is done on startup too, not only after the first interval.
  /// </summary>
  protected virtual bool RunsOnStartup => true;

  /// <summary>
  /// Does the work.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  /// <param name="stoppingToken">Cancels when the service stops.</param>
  protected abstract Task Work(DateTime nowUtc, CancellationToken stoppingToken);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(interval);
    if (RunsOnStartup)
    {
      await Run(DateTime.UtcNow, stoppingToken).ConfigureAwait(false);
    }

    while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
    {
      await Run(DateTime.UtcNow, stoppingToken).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Does the work once and logs a failure.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  /// <param name="stoppingToken">Cancels when the service stops.</param>
  public async Task Run(DateTime nowUtc, CancellationToken stoppingToken = default)
  {
    try
    {
      await Work(nowUtc, stoppingToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
    {
      // the service stops
    }
    catch (Exception e) when (TransientFailureHandler.IsTransient(e))
    {
      logger.LogWarning("{Worker} paused, because a service is temporarily unavailable: {Error}", GetType().Name, e.GetBaseException().Message);
    }
    catch (Exception e)
    {
      logger.LogError(e, "{Worker} failed.", GetType().Name);
    }
  }
}
