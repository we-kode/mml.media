using Media.API.Services.Evaluation;
using Media.API.Services.Livestreaming;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Evaluation;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Evaluation;
using Microsoft.Extensions.Hosting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Adds the buffered plays, the counted listeners and the sampled usage and clients of livestreams to the counters every minute, as the only writer of the counters. Once a day
/// sums up finished years and deletes counters older than the configured retentions.
/// </summary>
public class StatisticsWorker(
  PlayBuffer buffer,
  ListenerCounter counter,
  LivestreamStatistics livestreams,
  ILivestreamReconciler reconciler,
  LivestreamSessions sessions,
  IStatisticsRepository repository,
  ISettingRepository settings) : BackgroundService
{
  private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
  private DateOnly maintained;

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(Interval);
    do
    {
      await Run(DateTime.UtcNow).ConfigureAwait(false);
    }
    while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
  }

  public override async Task StopAsync(CancellationToken cancellationToken)
  {
    await base.StopAsync(cancellationToken).ConfigureAwait(false);
    await Run(DateTime.UtcNow).ConfigureAwait(false);
  }

  /// <summary>
  /// Stores the buffered plays, the sampled livestreams and the counted listeners, which include the clients listening to livestreams, and runs the daily maintenance if it did not run on the current day.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  public async Task Run(DateTime nowUtc)
  {
    try
    {
      var plays = buffer.Take();
      try
      {
        if (plays.Count > 0)
        {
          await repository.Add(plays).ConfigureAwait(false);
        }
      }
      catch
      {
        buffer.Return(plays);
        throw;
      }

      var enabled = StatisticsSettings.Enabled(settings.Get(StatisticsSettings.EnabledKey, string.Empty));
      if (enabled)
      {
        var clients = sessions.ListeningClients();
        livestreams.Sample(nowUtc, reconciler.Statuses, clients);
        foreach (var client in clients.Values.SelectMany(c => c).Distinct())
        {
          counter.Add(client, nowUtc);
        }
      }

      var counts = counter.Counts(nowUtc);
      try
      {
        if (counts.Count > 0)
        {
          await repository.SetListeners(counts).ConfigureAwait(false);
        }
      }
      catch
      {
        counter.Retry(counts);
        throw;
      }

      var usage = livestreams.Take();
      try
      {
        if (enabled && (usage.Hours.Count > 0 || usage.Days.Count > 0))
        {
          await repository.AddLivestreamUsage(usage.Hours, usage.Days).ConfigureAwait(false);
        }
      }
      catch
      {
        livestreams.Return(usage);
        throw;
      }

      var livestreamListeners = livestreams.Listeners.Counts(nowUtc);
      try
      {
        if (livestreamListeners.Count > 0)
        {
          await repository.SetLivestreamListeners(livestreamListeners).ConfigureAwait(false);
        }
      }
      catch
      {
        livestreams.Listeners.Retry(livestreamListeners);
        throw;
      }

      var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, TimeZoneInfo.Local));
      if (today == maintained)
      {
        return;
      }

      await repository.Rollup(today.Year - 1).ConfigureAwait(false);
      var retentionDays = StatisticsSettings.RetentionDays(settings.Get(StatisticsSettings.RetentionDaysKey, string.Empty));
      var years = StatisticsSettings.Years(settings.Get(StatisticsSettings.YearsKey, string.Empty));
      await repository.Cleanup(today.AddDays(-retentionDays), today.Year - years + 1).ConfigureAwait(false);
      maintained = today;
    }
    catch (Exception e)
    {
      Console.WriteLine($"Maintenance of the statistics failed: {e.Message}");
    }
  }
}
