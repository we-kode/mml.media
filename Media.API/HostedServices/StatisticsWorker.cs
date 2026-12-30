using Media.API.Services.Evaluation;
using Media.API.Services.Livestreaming;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Evaluation;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Evaluation;
using Microsoft.Extensions.Logging;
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
  ISettingRepository settings,
  ILogger<StatisticsWorker> logger) : PeriodicWorker(TimeSpan.FromMinutes(1), logger)
{
  private DateOnly maintained;

  public override async Task StopAsync(CancellationToken cancellationToken)
  {
    await base.StopAsync(cancellationToken).ConfigureAwait(false);
    await Run(DateTime.UtcNow, CancellationToken.None).ConfigureAwait(false);
  }

  /// <summary>
  /// Stores the buffered plays, the sampled livestreams and the counted listeners, which include the clients listening to livestreams, and runs the daily maintenance if it did not run on the current day.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  /// <param name="stoppingToken">Cancels when the service stops.</param>
  protected override async Task Work(DateTime nowUtc, CancellationToken stoppingToken)
  {
    var plays = buffer.Take();
    await Store(plays.Count > 0, () => repository.Add(plays), () => buffer.Return(plays)).ConfigureAwait(false);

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
    await Store(counts.Count > 0, () => repository.SetListeners(counts), () => counter.Retry(counts)).ConfigureAwait(false);

    var usage = livestreams.Take();
    await Store(enabled && (usage.Hours.Count > 0 || usage.Days.Count > 0), () => repository.AddLivestreamUsage(usage.Hours, usage.Days), () => livestreams.Return(usage)).ConfigureAwait(false);

    var livestreamListeners = livestreams.Listeners.Counts(nowUtc);
    await Store(livestreamListeners.Count > 0, () => repository.SetLivestreamListeners(livestreamListeners), () => livestreams.Listeners.Retry(livestreamListeners)).ConfigureAwait(false);

    await Maintain(LocalTime.Day(nowUtc)).ConfigureAwait(false);
  }

  private async Task Maintain(DateOnly today)
  {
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

  // values, which could not be stored, are kept for the next run
  private static async Task Store(bool hasValues, Func<Task> store, Action keep)
  {
    if (!hasValues)
    {
      return;
    }

    try
    {
      await store().ConfigureAwait(false);
    }
    catch
    {
      keep();
      throw;
    }
  }
}
