using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Recordings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Measures once the loudness peaks of the records indexed before the waveform, the newest first, one after the other. New records get them
/// when they are indexed, records requested meanwhile on their first request.
/// </summary>
public class MeasurePeaks(IRecordRepository repository, IRecordPeaksService peaks, ILogger<MeasurePeaks> logger) : BackgroundService
{
  // time after the start, before the measuring begins, so it does not slow down the start
  private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    try
    {
      await Task.Delay(StartDelay, stoppingToken).ConfigureAwait(false);
      await Run(stoppingToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
    {
      // stopped with the service; the rest is measured on the next start
    }
  }

  /// <summary>
  /// Measures the peaks of all records without peaks, the newest first.
  /// </summary>
  /// <param name="cancellationToken">Stops the measuring.</param>
  /// <returns>The number of records, whose peaks were measured.</returns>
  public async Task<int> Run(CancellationToken cancellationToken)
  {
    var ids = repository.WithoutPeaks();
    if (ids.Count == 0)
    {
      return 0;
    }

    if (logger.IsEnabled(LogLevel.Information))
    {
      logger.LogInformation("Measuring the peaks of {Count} records.", ids.Count);
    }

    var measured = 0;
    foreach (var id in ids)
    {
      // a record requested meanwhile has its peaks already
      if (repository.Peaks(id) == null && (await peaks.Measure(id, cancellationToken).ConfigureAwait(false)).Length > 0)
      {
        measured++;
      }
    }

    if (logger.IsEnabled(LogLevel.Information))
    {
      logger.LogInformation("Measured the peaks of {Measured} of {Count} records.", measured, ids.Count);
    }

    return measured;
  }
}
