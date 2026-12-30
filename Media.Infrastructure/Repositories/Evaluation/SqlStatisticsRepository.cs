using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Evaluation;
using Media.Application.Extensions;
using Media.Application.Models.Evaluation;
using Media.DBContext;
using Media.DBContext.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using static Media.Infrastructure.Repositories.Evaluation.StatisticsQueries;

namespace Media.Infrastructure.Repositories.Evaluation;

/// <summary>
/// Records the statistics. Only one writer may change the counters at a time, the statistics worker.
/// </summary>
public class SqlStatisticsRepository(Func<ApplicationDBContext> contextFactory) : IStatisticsRepository
{
  public async Task Add(IList<PlayReport> plays)
  {
    using var context = contextFactory();
    var recordIds = plays.Select(p => p.RecordId).Distinct().ToList();
    var durations = await context.Records
      .Where(r => recordIds.Contains(r.RecordId))
      .ToDictionaryAsync(r => r.RecordId, r => (int)Math.Ceiling(r.Duration.TotalSeconds))
      .ConfigureAwait(false);

    var records = new Dictionary<(DateOnly, Guid), StatsRecordDaily>();
    var hours = new Dictionary<DateTime, StatsHourly>();
    foreach (var play in plays)
    {
      if (!durations.TryGetValue(play.RecordId, out var duration))
      {
        continue;
      }

      var startedAt = DateTime.SpecifyKind(play.StartedAt, DateTimeKind.Utc);
      var day = LocalTime.Day(startedAt);
      var seconds = Math.Clamp(play.ListenedSeconds, 0, duration);
      var row = Get(records, (day, play.RecordId), () => new StatsRecordDaily { Day = day, RecordId = play.RecordId });
      row.Plays++;
      row.CompletedPlays += play.Completed ? 1 : 0;
      row.Skips += play.Skipped ? 1 : 0;
      row.ListenedSeconds += seconds;

      var hourUtc = new DateTime(startedAt.Year, startedAt.Month, startedAt.Day, startedAt.Hour, 0, 0, DateTimeKind.Utc);
      var hour = Get(hours, hourUtc, () => new StatsHourly { HourUtc = hourUtc });
      hour.Plays++;
      hour.ListenedSeconds += seconds;
    }

    var days = records.Keys.Select(k => k.Item1).Distinct().ToList();
    var hourKeys = hours.Keys.ToList();
    AddTo(context.StatsRecordDaily, records, await context.StatsRecordDaily
      .Where(s => days.Contains(s.Day) && recordIds.Contains(s.RecordId))
      .ToDictionaryAsync(s => (s.Day, s.RecordId))
      .ConfigureAwait(false), (row, added) =>
      {
        row.Plays += added.Plays;
        row.CompletedPlays += added.CompletedPlays;
        row.Skips += added.Skips;
        row.ListenedSeconds += added.ListenedSeconds;
      });
    AddTo(context.StatsHourly, hours, await context.StatsHourly
      .Where(s => hourKeys.Contains(s.HourUtc))
      .ToDictionaryAsync(s => s.HourUtc)
      .ConfigureAwait(false), (row, added) =>
      {
        row.Plays += added.Plays;
        row.ListenedSeconds += added.ListenedSeconds;
      });
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public Task SetListeners(IList<ListenerCount> counts) => SetListeners(counts, false);

  public Task SetLivestreamListeners(IList<ListenerCount> counts) => SetListeners(counts, true);

  private async Task SetListeners(IList<ListenerCount> counts, bool livestreams)
  {
    using var context = contextFactory();
    var hours = counts.GroupBy(c => c.HourUtc).ToDictionary(g => g.Key, g => new StatsHourly
    {
      HourUtc = DateTime.SpecifyKind(g.Key, DateTimeKind.Utc),
      Listeners = livestreams ? 0 : g.Max(c => c.HourListeners),
      LivestreamListeners = livestreams ? g.Max(c => c.HourListeners) : 0,
    });
    var days = counts.GroupBy(c => c.Day).ToDictionary(g => g.Key, g => new StatsDaily
    {
      Day = g.Key,
      ActiveListeners = livestreams ? 0 : g.Max(c => c.DayListeners),
      LivestreamListeners = livestreams ? g.Max(c => c.DayListeners) : 0,
    });
    var hourKeys = hours.Keys.ToList();
    var dayKeys = days.Keys.ToList();
    AddTo(context.StatsHourly, hours, await context.StatsHourly
      .Where(s => hourKeys.Contains(s.HourUtc))
      .ToDictionaryAsync(s => s.HourUtc)
      .ConfigureAwait(false), (row, added) =>
      {
        row.Listeners = Math.Max(row.Listeners, added.Listeners);
        row.LivestreamListeners = Math.Max(row.LivestreamListeners, added.LivestreamListeners);
      });
    AddTo(context.StatsDaily, days, await context.StatsDaily
      .Where(s => dayKeys.Contains(s.Day))
      .ToDictionaryAsync(s => s.Day)
      .ConfigureAwait(false), (row, added) =>
      {
        row.ActiveListeners = Math.Max(row.ActiveListeners, added.ActiveListeners);
        row.LivestreamListeners = Math.Max(row.LivestreamListeners, added.LivestreamListeners);
      });
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task AddLivestreamUsage(IList<LivestreamHourCounts> hours, IList<LivestreamDayClients> days)
  {
    using var context = contextFactory();
    var rows = hours.ToDictionary(c => (DateTime.SpecifyKind(c.HourUtc, DateTimeKind.Utc), c.LivestreamId), c => new StatsLivestreamHourly
    {
      HourUtc = DateTime.SpecifyKind(c.HourUtc, DateTimeKind.Utc),
      LivestreamId = c.LivestreamId,
      EnabledMinutes = c.EnabledMinutes,
      OnlineMinutes = c.OnlineMinutes,
      ListenerMinutes = c.ListenerMinutes,
      FallbackMinutes = c.FallbackMinutes,
      PeakListeners = c.PeakListeners,
      Clients = c.Clients,
    });
    var hourKeys = rows.Keys.Select(k => k.Item1).Distinct().ToList();
    var ids = rows.Keys.Select(k => k.LivestreamId).Distinct().ToList();
    AddTo(context.StatsLivestreamHourly, rows, await context.StatsLivestreamHourly
      .Where(s => hourKeys.Contains(s.HourUtc) && ids.Contains(s.LivestreamId))
      .ToDictionaryAsync(s => (s.HourUtc, s.LivestreamId))
      .ConfigureAwait(false), (row, added) =>
      {
        row.EnabledMinutes += added.EnabledMinutes;
        row.OnlineMinutes += added.OnlineMinutes;
        row.ListenerMinutes += added.ListenerMinutes;
        row.FallbackMinutes += added.FallbackMinutes;
        row.PeakListeners = Math.Max(row.PeakListeners, added.PeakListeners);
        row.Clients = Math.Max(row.Clients, added.Clients);
      });
    var dayRows = days.ToDictionary(d => (d.Day, d.LivestreamId), d => new StatsLivestreamDaily { Day = d.Day, LivestreamId = d.LivestreamId, Clients = d.Clients });
    var dayKeys = dayRows.Keys.Select(k => k.Day).Distinct().ToList();
    var dayIds = dayRows.Keys.Select(k => k.LivestreamId).Distinct().ToList();
    AddTo(context.StatsLivestreamDaily, dayRows, await context.StatsLivestreamDaily
      .Where(s => dayKeys.Contains(s.Day) && dayIds.Contains(s.LivestreamId))
      .ToDictionaryAsync(s => (s.Day, s.LivestreamId))
      .ConfigureAwait(false), (row, added) => row.Clients = Math.Max(row.Clients, added.Clients));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task<int> Rollup(int lastYear)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var rolledUp = RolledUpYear(context);
    if (rolledUp >= lastYear)
    {
      return 0;
    }

    var firstDay = FirstDailyDay(context);
    var count = 0;
    for (var year = Math.Max(rolledUp + 1, firstDay?.Year ?? lastYear + 1); year <= lastYear; year++)
    {
      var from = new DateOnly(year, 1, 1);
      var to = new DateOnly(year, 12, 31);
      await context.StatsRecordYearly.Where(s => s.Year == year).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsLivestreamYearly.Where(s => s.Year == year).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsHeatmapYearly.Where(s => s.Year == year).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsMonthYearly.Where(s => s.Year == year).ExecuteDeleteAsync().ConfigureAwait(false);

      context.StatsRecordYearly.AddRange(DailyRecordCounts(context, from, to).Select(c => new StatsRecordYearly
      {
        Year = year,
        RecordId = c.Id,
        Plays = (int)c.Plays,
        CompletedPlays = (int)c.Completed,
        Skips = (int)c.Skips,
        ListenedSeconds = c.Seconds,
      }));
      context.StatsLivestreamYearly.AddRange(DailyLivestreamUsage(context, from, to).Select(used => new StatsLivestreamYearly
      {
        Year = year,
        LivestreamId = used.Id,
        EnabledMinutes = (int)used.EnabledMinutes,
        OnlineMinutes = (int)used.OnlineMinutes,
        ListenerMinutes = used.ListenerMinutes,
        FallbackMinutes = used.FallbackMinutes,
        PeakListeners = used.PeakListeners,
        EnabledDays = (int)used.EnabledDays,
        ClientDays = used.ClientDays,
      }));
      context.StatsHeatmapYearly.AddRange(HourCells(context, from, to).Select(c => { c.Year = year; return c; }));
      context.StatsMonthYearly.AddRange(MonthCells(context, from, to));
      await context.SaveChangesAsync().ConfigureAwait(false);
      count++;
    }

    var setting = await context.Settings.FirstOrDefaultAsync(s => s.Key == StatisticsSettings.RolledUpYearKey).ConfigureAwait(false);
    if (setting == null)
    {
      context.Settings.Add(new Setting { Key = StatisticsSettings.RolledUpYearKey, Value = lastYear.ToString() });
    }
    else
    {
      setting.Value = lastYear.ToString();
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    scope.Complete();
    return count;
  }

  public async Task Cleanup(DateOnly firstDay, int firstYear)
  {
    using var context = contextFactory();
    var rolledUp = RolledUpYear(context);
    var dayCutoff = rolledUp < 1 ? DateOnly.MinValue : new[] { firstDay, new DateOnly(rolledUp, 12, 31).AddDays(1) }.Min();
    if (dayCutoff > DateOnly.MinValue)
    {
      var hourCutoff = UtcStart(dayCutoff);
      await context.StatsRecordDaily.Where(s => s.Day < dayCutoff).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsLivestreamDaily.Where(s => s.Day < dayCutoff).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsDaily.Where(s => s.Day < dayCutoff).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsHourly.Where(s => s.HourUtc < hourCutoff).ExecuteDeleteAsync().ConfigureAwait(false);
      await context.StatsLivestreamHourly.Where(s => s.HourUtc < hourCutoff).ExecuteDeleteAsync().ConfigureAwait(false);
    }

    await context.StatsRecordYearly.Where(s => s.Year < firstYear).ExecuteDeleteAsync().ConfigureAwait(false);
    await context.StatsLivestreamYearly.Where(s => s.Year < firstYear).ExecuteDeleteAsync().ConfigureAwait(false);
    await context.StatsHeatmapYearly.Where(s => s.Year < firstYear).ExecuteDeleteAsync().ConfigureAwait(false);
    await context.StatsMonthYearly.Where(s => s.Year < firstYear).ExecuteDeleteAsync().ConfigureAwait(false);
  }

  /// <summary>
  /// Adds the rows to the stored rows with the same key and inserts the others.
  /// </summary>
  private static void AddTo<TKey, TRow>(DbSet<TRow> set, Dictionary<TKey, TRow> rows, Dictionary<TKey, TRow> stored, Action<TRow, TRow> add)
    where TKey : notnull
    where TRow : class
  {
    foreach (var (key, row) in rows)
    {
      if (stored.TryGetValue(key, out var existing))
      {
        add(existing, row);
      }
      else
      {
        set.Add(row);
      }
    }
  }
}
