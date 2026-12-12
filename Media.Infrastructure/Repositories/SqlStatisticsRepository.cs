using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Models.Statistics;
using Media.DBContext;
using Media.DBContext.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using static Media.Infrastructure.Repositories.StatisticsQueries;

namespace Media.Infrastructure.Repositories;

/// <summary>
/// Records the statistics. Only one writer may change the counters at a time, the statistics worker.
/// </summary>
public class SqlStatisticsRepository(Func<ApplicationDBContext> contextFactory) : IStatisticsRepository
{
  public async Task Add(IList<PlayReport> plays)
  {
    using var context = contextFactory();
    var recordIds = plays.Where(p => p.RecordId != null).Select(p => p.RecordId!.Value).Distinct().ToList();
    var livestreamIds = plays.Where(p => p.LivestreamId != null).Select(p => p.LivestreamId!.Value).Distinct().ToList();
    var durations = await context.Records
      .Where(r => recordIds.Contains(r.RecordId))
      .ToDictionaryAsync(r => r.RecordId, r => (int)Math.Ceiling(r.Duration.TotalSeconds))
      .ConfigureAwait(false);
    var livestreams = (await context.Livestreams
      .Where(l => livestreamIds.Contains(l.RecordId))
      .Select(l => l.RecordId)
      .ToListAsync()
      .ConfigureAwait(false)).ToHashSet();

    var records = new Dictionary<(DateOnly, Guid), StatsRecordDaily>();
    var streams = new Dictionary<(DateOnly, Guid), StatsLivestreamDaily>();
    var hours = new Dictionary<DateTime, StatsHourly>();
    foreach (var play in plays)
    {
      var startedAt = DateTime.SpecifyKind(play.StartedAt, DateTimeKind.Utc);
      var day = LocalDay(startedAt);
      int seconds;
      if (play.RecordId is Guid recordId && durations.TryGetValue(recordId, out var duration))
      {
        seconds = Math.Clamp(play.ListenedSeconds, 0, duration);
        var row = Get(records, (day, recordId), () => new StatsRecordDaily { Day = day, RecordId = recordId });
        row.Plays++;
        row.CompletedPlays += play.Completed ? 1 : 0;
        row.Skips += play.Skipped ? 1 : 0;
        row.ListenedSeconds += seconds;
      }
      else if (play.LivestreamId is Guid livestreamId && livestreams.Contains(livestreamId))
      {
        seconds = Math.Clamp(play.ListenedSeconds, 0, StatisticsLimits.MaxListenedSeconds);
        var row = Get(streams, (day, livestreamId), () => new StatsLivestreamDaily { Day = day, LivestreamId = livestreamId });
        row.Starts++;
        row.ListenedSeconds += seconds;
      }
      else
      {
        continue;
      }

      var hourUtc = new DateTime(startedAt.Year, startedAt.Month, startedAt.Day, startedAt.Hour, 0, 0, DateTimeKind.Utc);
      var hour = Get(hours, hourUtc, () => new StatsHourly { HourUtc = hourUtc });
      hour.Plays++;
      hour.ListenedSeconds += seconds;
    }

    var days = records.Keys.Select(k => k.Item1).Concat(streams.Keys.Select(k => k.Item1)).Distinct().ToList();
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
    AddTo(context.StatsLivestreamDaily, streams, await context.StatsLivestreamDaily
      .Where(s => days.Contains(s.Day) && livestreamIds.Contains(s.LivestreamId))
      .ToDictionaryAsync(s => (s.Day, s.LivestreamId))
      .ConfigureAwait(false), (row, added) =>
      {
        row.Starts += added.Starts;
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

  public async Task SetListeners(IList<ListenerCount> counts)
  {
    using var context = contextFactory();
    var hours = counts.GroupBy(c => c.HourUtc).ToDictionary(g => g.Key, g => new StatsHourly { HourUtc = DateTime.SpecifyKind(g.Key, DateTimeKind.Utc), Listeners = g.Max(c => c.HourListeners) });
    var days = counts.GroupBy(c => c.Day).ToDictionary(g => g.Key, g => new StatsDaily { Day = g.Key, ActiveListeners = g.Max(c => c.DayListeners) });
    var hourKeys = hours.Keys.ToList();
    var dayKeys = days.Keys.ToList();
    AddTo(context.StatsHourly, hours, await context.StatsHourly
      .Where(s => hourKeys.Contains(s.HourUtc))
      .ToDictionaryAsync(s => s.HourUtc)
      .ConfigureAwait(false), (row, added) => row.Listeners = Math.Max(row.Listeners, added.Listeners));
    AddTo(context.StatsDaily, days, await context.StatsDaily
      .Where(s => dayKeys.Contains(s.Day))
      .ToDictionaryAsync(s => s.Day)
      .ConfigureAwait(false), (row, added) => row.ActiveListeners = Math.Max(row.ActiveListeners, added.ActiveListeners));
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
      var plays = DailyLivestreamCounts(context, from, to).ToDictionary(c => c.Id);
      var usage = DailyLivestreamUsage(context, from, to).ToDictionary(c => c.Id);
      context.StatsLivestreamYearly.AddRange(plays.Keys.Union(usage.Keys).Select(id =>
      {
        var played = plays.GetValueOrDefault(id);
        var used = usage.GetValueOrDefault(id);
        return new StatsLivestreamYearly
        {
          Year = year,
          LivestreamId = id,
          Starts = (int)(played?.Plays ?? 0),
          ListenedSeconds = played?.Seconds ?? 0,
          EnabledMinutes = (int)(used?.EnabledMinutes ?? 0),
          OnlineMinutes = (int)(used?.OnlineMinutes ?? 0),
          ListenerMinutes = used?.ListenerMinutes ?? 0,
          FallbackMinutes = used?.FallbackMinutes ?? 0,
          PeakListeners = used?.PeakListeners ?? 0,
          EnabledDays = (int)(used?.EnabledDays ?? 0),
          ClientDays = used?.ClientDays ?? 0,
        };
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
