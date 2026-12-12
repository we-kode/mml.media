using Media.Application.Models.Statistics;
using Media.DBContext;
using Media.DBContext.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Infrastructure.Repositories;

/// <summary>
/// Queries of the statistics counters shared by recording and evaluation.
/// </summary>
internal static class StatisticsQueries
{
  /// <summary>
  /// Summed counters of a record or livestream.
  /// </summary>
  internal sealed record Counts(Guid Id, long Plays, long Completed, long Skips, long Seconds);

  /// <summary>
  /// Summed counters of a day.
  /// </summary>
  internal sealed record DayCounts(DateOnly Day, long Plays, long Seconds, int Listeners);

  /// <summary>
  /// Summed usage counters of a livestream, sampled every minute.
  /// </summary>
  internal sealed record UsageCounts(Guid Id, long EnabledMinutes, long OnlineMinutes, long ListenerMinutes, long FallbackMinutes, int PeakListeners, long EnabledDays, long ClientDays);

  /// <summary>
  /// Reads the rolled up years of the period from the yearly counters and the other days from the daily counters.
  /// </summary>
  internal static List<T> FromSources<T>(
    ApplicationDBContext context,
    StatisticsPeriod period,
    Func<int, int, IEnumerable<T>> yearly,
    Func<DateOnly, DateOnly, IEnumerable<T>> daily)
  {
    var (years, days) = Sources(context, period);
    var rows = yearly(years.From, years.To).ToList();
    if (days is (DateOnly from, DateOnly to))
    {
      rows.AddRange(daily(from, to));
    }

    return rows;
  }

  /// <summary>
  /// Returns the counters per record of the period.
  /// </summary>
  internal static List<Counts> RecordCounts(ApplicationDBContext context, StatisticsPeriod period) =>
    Merge(FromSources(
      context,
      period,
      (from, to) => context.StatsRecordYearly
        .Where(s => s.Year >= from && s.Year <= to)
        .GroupBy(s => s.RecordId)
        .Select(g => new Counts(g.Key, g.Sum(s => (long)s.Plays), g.Sum(s => (long)s.CompletedPlays), g.Sum(s => (long)s.Skips), g.Sum(s => s.ListenedSeconds))),
      (from, to) => DailyRecordCounts(context, from, to)));

  /// <summary>
  /// Returns the counters per livestream of the period.
  /// </summary>
  internal static List<Counts> LivestreamCounts(ApplicationDBContext context, StatisticsPeriod period) =>
    Merge(FromSources(
      context,
      period,
      (from, to) => context.StatsLivestreamYearly
        .Where(s => s.Year >= from && s.Year <= to && s.Starts > 0)
        .GroupBy(s => s.LivestreamId)
        .Select(g => new Counts(g.Key, g.Sum(s => (long)s.Starts), 0, 0, g.Sum(s => s.ListenedSeconds))),
      (from, to) => DailyLivestreamCounts(context, from, to)));

  /// <summary>
  /// Returns the usage counters per livestream of the period.
  /// </summary>
  internal static List<UsageCounts> LivestreamUsage(ApplicationDBContext context, StatisticsPeriod period) =>
    [.. FromSources(
      context,
      period,
      (from, to) => context.StatsLivestreamYearly
        .Where(s => s.Year >= from && s.Year <= to)
        .GroupBy(s => s.LivestreamId)
        .Select(g => new UsageCounts(g.Key, g.Sum(s => (long)s.EnabledMinutes), g.Sum(s => (long)s.OnlineMinutes), g.Sum(s => s.ListenerMinutes),
          g.Sum(s => s.FallbackMinutes), g.Max(s => s.PeakListeners), g.Sum(s => (long)s.EnabledDays), g.Sum(s => s.ClientDays))),
      (from, to) => DailyLivestreamUsage(context, from, to))
      .GroupBy(c => c.Id)
      .Select(g => new UsageCounts(g.Key, g.Sum(c => c.EnabledMinutes), g.Sum(c => c.OnlineMinutes), g.Sum(c => c.ListenerMinutes),
        g.Sum(c => c.FallbackMinutes), g.Max(c => c.PeakListeners), g.Sum(c => c.EnabledDays), g.Sum(c => c.ClientDays)))];

  /// <summary>
  /// Returns the usage counters per livestream of the days from the hourly counters and the different clients of the days.
  /// </summary>
  internal static List<UsageCounts> DailyLivestreamUsage(ApplicationDBContext context, DateOnly from, DateOnly to)
  {
    var start = UtcStart(from);
    var end = UtcStart(to.AddDays(1));
    var hours = context.StatsLivestreamHourly
      .Where(s => s.HourUtc >= start && s.HourUtc < end)
      .Select(s => new { s.LivestreamId, s.HourUtc, s.EnabledMinutes, s.OnlineMinutes, s.ListenerMinutes, s.FallbackMinutes, s.PeakListeners })
      .AsEnumerable()
      .GroupBy(s => s.LivestreamId)
      .ToDictionary(g => g.Key, g => g.ToList());
    var clients = context.StatsLivestreamDaily
      .Where(s => s.Day >= from && s.Day <= to && s.Clients > 0)
      .GroupBy(s => s.LivestreamId)
      .Select(g => new { Id = g.Key, Clients = g.Sum(s => (long)s.Clients) })
      .ToDictionary(c => c.Id, c => c.Clients);
    return [.. hours.Keys.Union(clients.Keys).Select(id =>
    {
      var rows = hours.GetValueOrDefault(id) ?? [];
      return new UsageCounts(
        id,
        rows.Sum(s => (long)s.EnabledMinutes),
        rows.Sum(s => (long)s.OnlineMinutes),
        rows.Sum(s => s.ListenerMinutes),
        rows.Sum(s => s.FallbackMinutes),
        rows.Count > 0 ? rows.Max(s => s.PeakListeners) : 0,
        rows.Where(s => s.EnabledMinutes > 0).Select(s => LocalDay(DateTime.SpecifyKind(s.HourUtc, DateTimeKind.Utc))).Distinct().Count(),
        clients.GetValueOrDefault(id));
    })];
  }

  /// <summary>
  /// Returns the counters per year, month and weekday of the period.
  /// </summary>
  internal static List<StatsMonthYearly> MonthCells(ApplicationDBContext context, StatisticsPeriod period) =>
    FromSources(
      context,
      period,
      (from, to) => context.StatsMonthYearly.Where(s => s.Year >= from && s.Year <= to),
      (from, to) => MonthCells(context, from, to));

  /// <summary>
  /// Returns the counters per weekday and hour in UTC of the period.
  /// </summary>
  internal static List<StatsHeatmapYearly> HourCells(ApplicationDBContext context, StatisticsPeriod period) =>
    FromSources(
      context,
      period,
      (from, to) => context.StatsHeatmapYearly.Where(s => s.Year >= from && s.Year <= to),
      (from, to) => HourCells(context, from, to));

  /// <summary>
  /// Returns the daily counters per record of the days.
  /// </summary>
  internal static List<Counts> DailyRecordCounts(ApplicationDBContext context, DateOnly from, DateOnly to) =>
    [.. context.StatsRecordDaily
      .Where(s => s.Day >= from && s.Day <= to)
      .GroupBy(s => s.RecordId)
      .Select(g => new Counts(g.Key, g.Sum(s => (long)s.Plays), g.Sum(s => (long)s.CompletedPlays), g.Sum(s => (long)s.Skips), g.Sum(s => s.ListenedSeconds)))];

  /// <summary>
  /// Returns the daily counters per livestream of the days with starts.
  /// </summary>
  internal static List<Counts> DailyLivestreamCounts(ApplicationDBContext context, DateOnly from, DateOnly to) =>
    [.. context.StatsLivestreamDaily
      .Where(s => s.Day >= from && s.Day <= to && s.Starts > 0)
      .GroupBy(s => s.LivestreamId)
      .Select(g => new Counts(g.Key, g.Sum(s => (long)s.Starts), 0, 0, g.Sum(s => s.ListenedSeconds)))];

  /// <summary>
  /// Returns the counters of all days with plays or listeners in the range.
  /// </summary>
  internal static List<DayCounts> Days(ApplicationDBContext context, DateOnly from, DateOnly to)
  {
    var records = context.StatsRecordDaily
      .Where(s => s.Day >= from && s.Day <= to)
      .GroupBy(s => s.Day)
      .Select(g => new { Day = g.Key, Plays = g.Sum(s => (long)s.Plays), Seconds = g.Sum(s => s.ListenedSeconds) })
      .ToList();
    var livestreams = context.StatsLivestreamDaily
      .Where(s => s.Day >= from && s.Day <= to && s.Starts > 0)
      .GroupBy(s => s.Day)
      .Select(g => new { Day = g.Key, Plays = g.Sum(s => (long)s.Starts), Seconds = g.Sum(s => s.ListenedSeconds) })
      .ToList();
    var listeners = context.StatsDaily.Where(s => s.Day >= from && s.Day <= to).ToDictionary(s => s.Day, s => s.ActiveListeners);
    return [.. records.Concat(livestreams)
      .Concat(listeners.Keys.Select(day => new { Day = day, Plays = 0L, Seconds = 0L }))
      .GroupBy(c => c.Day)
      .Select(g => new DayCounts(g.Key, g.Sum(c => c.Plays), g.Sum(c => c.Seconds), listeners.GetValueOrDefault(g.Key)))
      .OrderBy(d => d.Day)];
  }

  /// <summary>
  /// Sums the days of the range with plays or listeners per year, month and weekday.
  /// </summary>
  internal static List<StatsMonthYearly> MonthCells(ApplicationDBContext context, DateOnly from, DateOnly to)
  {
    var cells = new Dictionary<(int, int, int), StatsMonthYearly>();
    foreach (var counts in Days(context, from, to).Where(d => d.Plays > 0 || d.Listeners > 0))
    {
      var day = counts.Day;
      var weekday = (int)day.DayOfWeek;
      var cell = Get(cells, (day.Year, day.Month, weekday), () => new StatsMonthYearly { Year = day.Year, Month = day.Month, Weekday = weekday });
      cell.Plays += (int)counts.Plays;
      cell.ListenedSeconds += counts.Seconds;
      cell.SumActiveListeners += counts.Listeners;
      cell.ListeningDays++;
    }

    return [.. cells.Values];
  }

  /// <summary>
  /// Sums the hours of the days in the range with plays or listeners per weekday and hour in UTC.
  /// </summary>
  internal static List<StatsHeatmapYearly> HourCells(ApplicationDBContext context, DateOnly from, DateOnly to)
  {
    var start = UtcStart(from);
    var end = UtcStart(to.AddDays(1));
    var cells = new Dictionary<(int, int), StatsHeatmapYearly>();
    foreach (var counts in context.StatsHourly.Where(s => s.HourUtc >= start && s.HourUtc < end && (s.Plays > 0 || s.Listeners > 0)))
    {
      var hour = DateTime.SpecifyKind(counts.HourUtc, DateTimeKind.Utc);
      var weekday = (int)hour.DayOfWeek;
      var cell = Get(cells, (weekday, hour.Hour), () => new StatsHeatmapYearly { Weekday = weekday, Hour = hour.Hour });
      cell.Plays += counts.Plays;
      cell.ListenedSeconds += counts.ListenedSeconds;
      cell.SumListeners += counts.Listeners;
      cell.ListeningHours++;
    }

    return [.. cells.Values];
  }

  /// <summary>
  /// Returns the first day with daily counters or null if none exist.
  /// </summary>
  internal static DateOnly? FirstDailyDay(ApplicationDBContext context) =>
    new[]
    {
      context.StatsRecordDaily.Min(s => (DateOnly?)s.Day),
      context.StatsLivestreamDaily.Min(s => (DateOnly?)s.Day),
      context.StatsDaily.Min(s => (DateOnly?)s.Day),
      context.StatsLivestreamHourly.Min(s => (DateTime?)s.HourUtc) is DateTime hour ? LocalDay(DateTime.SpecifyKind(hour, DateTimeKind.Utc)) : null,
    }.Min();

  /// <summary>
  /// Returns the last year summed up into yearly counters or 0 if none was.
  /// </summary>
  internal static int RolledUpYear(ApplicationDBContext context) =>
    int.TryParse(context.Settings.Where(s => s.Key == StatisticsSettings.RolledUpYearKey).Select(s => s.Value).FirstOrDefault(), out var year) ? year : 0;

  /// <summary>
  /// Returns the day in the time zone of the server.
  /// </summary>
  internal static DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local));

  /// <summary>
  /// Returns the start of the day in the time zone of the server in UTC.
  /// </summary>
  internal static DateTime UtcStart(DateOnly day) =>
    TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), TimeZoneInfo.Local);

  /// <summary>
  /// Returns the value of the key, which is created and added if it is missing.
  /// </summary>
  internal static TValue Get<TKey, TValue>(Dictionary<TKey, TValue> values, TKey key, Func<TValue> create) where TKey : notnull
  {
    if (!values.TryGetValue(key, out var value))
    {
      value = create();
      values[key] = value;
    }

    return value;
  }

  private static ((int From, int To) Years, (DateOnly From, DateOnly To)? Days) Sources(ApplicationDBContext context, StatisticsPeriod period)
  {
    if (!period.Yearly)
    {
      return ((1, 0), period.From <= period.To ? (period.From, period.To) : null);
    }

    var rolledUp = RolledUpYear(context);
    var firstDailyYear = Math.Max(period.From.Year, rolledUp + 1);
    return (
      (period.From.Year, Math.Min(period.To.Year, rolledUp)),
      firstDailyYear <= period.To.Year ? (new DateOnly(firstDailyYear, 1, 1), new DateOnly(period.To.Year, 12, 31)) : null);
  }

  private static List<Counts> Merge(List<Counts> counts) =>
    [.. counts
      .GroupBy(c => c.Id)
      .Select(g => new Counts(g.Key, g.Sum(c => c.Plays), g.Sum(c => c.Completed), g.Sum(c => c.Skips), g.Sum(c => c.Seconds)))];
}
