using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Statistics;
using Media.Application.Types;
using Media.DBContext;
using System;
using System.Collections.Generic;
using System.Linq;
using static Media.Infrastructure.Repositories.StatisticsQueries;
using Record = Media.Application.Models.Record;

namespace Media.Infrastructure.Repositories;

public class SqlStatisticsEvaluationRepository(Func<ApplicationDBContext> contextFactory) : IStatisticsEvaluationRepository
{
  public (DateOnly? FirstDay, int? FirstYear) Range()
  {
    using var context = contextFactory();
    var firstDay = FirstDailyDay(context);
    var years = new[]
    {
      context.StatsRecordYearly.Min(s => (int?)s.Year),
      context.StatsLivestreamYearly.Min(s => (int?)s.Year),
      context.StatsMonthYearly.Min(s => (int?)s.Year),
      firstDay?.Year,
    };
    return (firstDay, years.Min());
  }

  public IList<StatisticsLivestreamUsage> Livestreams(StatisticsPeriod period)
  {
    using var context = contextFactory();
    var usage = LivestreamUsage(context, period);
    var ids = usage.Select(u => u.Id).ToList();
    var titles = context.Livestreams.Where(l => ids.Contains(l.RecordId)).ToDictionary(l => l.RecordId, l => l.Title);
    var points = new Dictionary<Guid, List<StatisticsLivestreamPoint>>();
    if (!period.Yearly)
    {
      var start = UtcStart(period.From);
      var end = UtcStart(period.To.AddDays(1));
      var hourly = period.To.DayNumber - period.From.DayNumber < 2;
      var dailyClients = context.StatsLivestreamDaily
        .Where(s => s.Day >= period.From && s.Day <= period.To && s.Clients > 0 && ids.Contains(s.LivestreamId))
        .ToDictionary(s => (s.LivestreamId, s.Day), s => s.Clients);
      points = context.StatsLivestreamHourly
        .Where(s => s.HourUtc >= start && s.HourUtc < end && ids.Contains(s.LivestreamId))
        .AsEnumerable()
        .GroupBy(s => s.LivestreamId)
        .ToDictionary(g => g.Key, g => g
          .GroupBy(s => hourly ? DateTime.SpecifyKind(s.HourUtc, DateTimeKind.Utc) : UtcStart(LocalDay(DateTime.SpecifyKind(s.HourUtc, DateTimeKind.Utc))))
          .OrderBy(p => p.Key)
          .Select(p => new StatisticsLivestreamPoint
          {
            StartUtc = p.Key,
            PeakListeners = p.Max(s => s.PeakListeners),
            AverageListeners = Ratio(p.Sum(s => s.ListenerMinutes), p.Sum(s => (long)s.OnlineMinutes)),
            Clients = hourly ? p.Max(s => s.Clients) : dailyClients.GetValueOrDefault((g.Key, LocalDay(p.Key))),
          })
          .ToList());
    }

    return [.. usage
      .Select(u => new StatisticsLivestreamUsage
      {
        Id = u.Id,
        Name = titles.GetValueOrDefault(u.Id),
        PeakListeners = u.PeakListeners,
        AverageListeners = Ratio(u.ListenerMinutes, u.OnlineMinutes),
        FallbackShare = Ratio(u.FallbackMinutes, u.ListenerMinutes),
        AverageClientsPerDay = Ratio(u.ClientDays, u.EnabledDays),
        AverageMinutesPerClient = Ratio(u.ListenerMinutes, u.ClientDays),
        Availability = Ratio(u.OnlineMinutes, u.EnabledMinutes),
        Points = points.GetValueOrDefault(u.Id) ?? [],
      })
      .OrderBy(u => u.Name ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)];

    static double Ratio(long value, long total) => total > 0 ? (double)value / total : 0;
  }

  public StatisticsSummary Summary(StatisticsPeriod period)
  {
    using var context = contextFactory();
    var catalogue = context.Records.Count();
    return new StatisticsSummary { Current = Kpis(context, period, catalogue), Previous = Kpis(context, Previous(period), catalogue) };
  }

  public IList<StatisticsTopItem> Top(StatisticsPeriod period, StatisticsDimension dimension, StatisticsMetric metric, int take)
  {
    using var context = contextFactory();
    var items = Items(context, period, dimension).Select(i => i.Item);
    return [.. (metric switch
      {
        StatisticsMetric.Time => items.OrderByDescending(i => i.ListenedSeconds).ThenByDescending(i => i.Plays),
        StatisticsMetric.SkipRate => items
          .Where(i => i.Skips > 0 && i.Plays >= StatisticsLimits.MinRatePlays)
          .OrderByDescending(i => (double)i.Skips / i.Plays)
          .ThenByDescending(i => i.Plays),
        _ => items.OrderByDescending(i => i.Plays).ThenByDescending(i => i.ListenedSeconds),
      })
      .ThenBy(i => i.Name)
      .Take(take)];
  }

  public StatisticsTrends Trends(StatisticsPeriod period, StatisticsDimension dimension, int take)
  {
    using var context = contextFactory();
    var current = Items(context, period, dimension).Where(i => i.Key != null).ToDictionary(i => i.Key!, i => i.Item);
    var previous = Items(context, Previous(period), dimension).Where(i => i.Key != null).ToDictionary(i => i.Key!, i => i.Item);
    var items = current.Keys.Union(previous.Keys).Select(key =>
    {
      var before = previous.GetValueOrDefault(key);
      var item = current.GetValueOrDefault(key) ?? new StatisticsTopItem { Id = before!.Id, Name = before.Name, Detail = before.Detail, Variants = before.Variants };
      item.PreviousPlays = before?.Plays ?? 0;
      return item;
    }).ToList();
    return new StatisticsTrends
    {
      Rising = [.. items
        .Where(i => i.Plays > i.PreviousPlays)
        .OrderByDescending(i => i.Plays - i.PreviousPlays).ThenByDescending(i => i.Plays).ThenBy(i => i.Name)
        .Take(take)],
      Falling = [.. items
        .Where(i => i.Plays < i.PreviousPlays)
        .OrderBy(i => i.Plays - i.PreviousPlays).ThenByDescending(i => i.PreviousPlays).ThenBy(i => i.Name)
        .Take(take)],
    };
  }

  public IList<StatisticsTopItem> Discovered(StatisticsPeriod period, int take)
  {
    using var context = contextFactory();
    var earlier = EarlierRecords(context, period.From);
    return earlier.Count == 0 ? [] : [.. Items(context, period, StatisticsDimension.Record)
      .Select(i => i.Item)
      .Where(i => i.Id is Guid id && !earlier.Contains(id))
      .OrderByDescending(i => i.Plays).ThenBy(i => i.Name)
      .Take(take)];
  }

  public StatisticsGenreTrend GenreTrend(StatisticsPeriod period, int take)
  {
    using var context = contextFactory();
    Func<DateOnly, DateOnly> bucket = period.Yearly
      ? d => new DateOnly(d.Year, 1, 1)
      : period.To.DayNumber - period.From.DayNumber < StatisticsLimits.WeeklyGenreDays
        ? d => d.AddDays(-(((int)d.DayOfWeek + 6) % 7))
        : d => new DateOnly(d.Year, d.Month, 1);
    var buckets = new List<DateOnly>();
    for (var day = period.From; day <= period.To; day = day.AddDays(1))
    {
      var start = bucket(day);
      if (buckets.Count == 0 || buckets[^1] != start)
      {
        buckets.Add(start);
      }
    }

    var plays = FromSources(
      context,
      period,
      (firstYear, lastYear) => (from s in context.StatsRecordYearly
                                where s.Year >= firstYear && s.Year <= lastYear
                                join r in context.Records on s.RecordId equals r.RecordId into records
                                from r in records.DefaultIfEmpty()
                                group s by new { s.Year, GenreId = r == null ? null : r.GenreId } into g
                                select new { g.Key.Year, g.Key.GenreId, Plays = g.Sum(s => (long)s.Plays) })
        .AsEnumerable()
        .Select(c => (Bucket: new DateOnly(c.Year, 1, 1), c.GenreId, c.Plays)),
      (first, last) => (from s in context.StatsRecordDaily
                        where s.Day >= first && s.Day <= last
                        join r in context.Records on s.RecordId equals r.RecordId into records
                        from r in records.DefaultIfEmpty()
                        group s by new { s.Day, GenreId = r == null ? null : r.GenreId } into g
                        select new { g.Key.Day, g.Key.GenreId, Plays = g.Sum(s => (long)s.Plays) })
        .AsEnumerable()
        .Select(c => (Bucket: bucket(c.Day), c.GenreId, c.Plays)));

    var genreIds = plays
      .Where(p => p.GenreId != null)
      .GroupBy(p => p.GenreId!.Value)
      .OrderByDescending(g => g.Sum(p => p.Plays))
      .Select(g => g.Key)
      .ToList();
    var names = context.Genres.Where(g => genreIds.Contains(g.GenreId)).ToDictionary(g => g.GenreId, g => g.Name);
    var sums = plays.GroupBy(p => (p.Bucket, p.GenreId)).ToDictionary(g => g.Key, g => g.Sum(p => p.Plays));
    var totals = plays.GroupBy(p => p.Bucket).ToDictionary(g => g.Key, g => g.Sum(p => p.Plays));
    return new StatisticsGenreTrend
    {
      Buckets = buckets,
      Totals = [.. buckets.Select(b => totals.GetValueOrDefault(b))],
      Genres = [.. genreIds
        .Where(names.ContainsKey)
        .Take(take)
        .Select(id => new StatisticsGenreSeries
        {
          Id = id,
          Name = names[id],
          Plays = [.. buckets.Select(b => sums.GetValueOrDefault((b, (Guid?)id)))],
        })],
    };
  }

  /// <summary>
  /// Groups the plays of the period by the dimension. The key identifies the entry, it is null for unknown or deleted entries.
  /// </summary>
  private static List<(string? Key, StatisticsTopItem Item)> Items(ApplicationDBContext context, StatisticsPeriod period, StatisticsDimension dimension)
  {
    if (dimension == StatisticsDimension.Livestream)
    {
      var streams = LivestreamCounts(context, period);
      var streamIds = streams.Select(c => c.Id).ToList();
      var titles = context.Livestreams.Where(l => streamIds.Contains(l.RecordId)).ToDictionary(l => l.RecordId, l => l.Title);
      return [.. streams
        .GroupBy(c => titles.ContainsKey(c.Id) ? c.Id : (Guid?)null)
        .Select(g => (g.Key?.ToString(), new StatisticsTopItem
        {
          Id = g.Key,
          Name = g.Key is Guid id ? titles[id] : null,
          Plays = g.Sum(c => c.Plays),
          ListenedSeconds = g.Sum(c => c.Seconds),
          Variants = g.Count(),
        }))];
    }

    var counts = RecordCounts(context, period);
    var ids = counts.Select(c => c.Id).ToList();
    var records = context.Records
      .Where(r => ids.Contains(r.RecordId))
      .Select(r => new
      {
        r.RecordId,
        r.Title,
        r.ArtistId,
        Artist = r.Artist != null ? r.Artist.Name : null,
        r.AlbumId,
        Album = r.Album != null ? r.Album.AlbumName : null,
        r.GenreId,
        Genre = r.Genre != null ? r.Genre.Name : null,
        r.LanguageId,
        Language = r.Language != null ? r.Language.Name : null,
      })
      .ToDictionary(r => r.RecordId);
    var played = counts.Select(c => (Counts: c, Record: records.GetValueOrDefault(c.Id)));
    return [.. played
      .GroupBy(p => p.Record == null ? null : dimension switch
      {
        StatisticsDimension.Artist => p.Record.ArtistId?.ToString(),
        StatisticsDimension.Album => p.Record.AlbumId?.ToString(),
        StatisticsDimension.Genre => p.Record.GenreId?.ToString(),
        StatisticsDimension.Language => p.Record.LanguageId?.ToString(),
        StatisticsDimension.TitleGroup => p.Record.Title.NormalizedTitle(),
        _ => p.Record.RecordId.ToString(),
      })
      .Select(g =>
      {
        var top = g.OrderByDescending(p => p.Counts.Plays).First().Record;
        return (g.Key, new StatisticsTopItem
        {
          Id = dimension == StatisticsDimension.TitleGroup || g.Key == null ? null : Guid.Parse(g.Key),
          Name = top == null || g.Key == null ? null : dimension switch
          {
            StatisticsDimension.Artist => top.Artist,
            StatisticsDimension.Album => top.Album,
            StatisticsDimension.Genre => top.Genre,
            StatisticsDimension.Language => top.Language,
            _ => top.Title,
          },
          Detail = dimension is StatisticsDimension.Record or StatisticsDimension.TitleGroup or StatisticsDimension.Album ? top?.Artist : null,
          Plays = g.Sum(p => p.Counts.Plays),
          CompletedPlays = g.Sum(p => p.Counts.Completed),
          Skips = g.Sum(p => p.Counts.Skips),
          ListenedSeconds = g.Sum(p => p.Counts.Seconds),
          Variants = g.Count(),
        });
      })];
  }

  public IList<StatisticsHeatmapCell> Heatmap(StatisticsPeriod period, HeatmapLayout layout, int utcOffsetMinutes)
  {
    using var context = contextFactory();
    if (layout == HeatmapLayout.WeekdayHour)
    {
      var cells = HourCells(context, period);

      const int week = 7 * 24 * 60;
      return [.. cells
        .GroupBy(c => ((((c.Weekday * 24 + c.Hour) * 60 + utcOffsetMinutes) % week) + week) % week / 60)
        .Where(g => g.Sum(c => c.Plays) > 0 || g.Sum(c => c.SumListeners) > 0)
        .Select(g => new StatisticsHeatmapCell
        {
          Row = g.Key / 24,
          Column = g.Key % 24,
          Plays = g.Sum(c => c.Plays),
          ListenedSeconds = g.Sum(c => c.ListenedSeconds),
          AverageListeners = Average(g.Sum(c => c.SumListeners), g.Sum(c => c.ListeningHours)),
        })
        .OrderBy(c => c.Row).ThenBy(c => c.Column)];
    }

    var monthCells = MonthCells(context, period);
    return [.. monthCells
      .GroupBy(c => layout == HeatmapLayout.YearMonth ? (c.Year, c.Month) : (c.Month, c.Weekday))
      .Where(g => g.Sum(c => c.Plays) > 0 || g.Sum(c => c.SumActiveListeners) > 0)
      .Select(g => new StatisticsHeatmapCell
      {
        Row = g.Key.Item1,
        Column = g.Key.Item2,
        Plays = g.Sum(c => c.Plays),
        ListenedSeconds = g.Sum(c => c.ListenedSeconds),
        AverageListeners = Average(g.Sum(c => c.SumActiveListeners), g.Sum(c => c.ListeningDays)),
      })
      .OrderBy(c => c.Row).ThenBy(c => c.Column)];
  }

  public IList<StatisticsTimelinePoint> Timeline(StatisticsPeriod period)
  {
    using var context = contextFactory();
    if (!period.Yearly)
    {
      return [.. Days(context, period.From, period.To).Select(d => new StatisticsTimelinePoint
      {
        Date = d.Day,
        Plays = d.Plays,
        ListenedSeconds = d.Seconds,
        ActiveListeners = d.Listeners,
      })];
    }

    return [.. MonthCells(context, period)
      .GroupBy(c => c.Year)
      .Where(g => g.Sum(c => c.ListeningDays) > 0)
      .Select(g => new StatisticsTimelinePoint
      {
        Date = new DateOnly(g.Key, 1, 1),
        Plays = g.Sum(c => c.Plays),
        ListenedSeconds = g.Sum(c => c.ListenedSeconds),
        ActiveListeners = Average(g.Sum(c => c.SumActiveListeners), g.Sum(c => c.ListeningDays)),
      })
      .OrderBy(p => p.Date)];
  }

  public Records Unplayed(StatisticsPeriod period, int skip, int take)
  {
    using var context = contextFactory();
    var played = RecordCounts(context, period).Where(c => c.Plays > 0).Select(c => c.Id).ToList();
    var query = context.Records.Where(r => !played.Contains(r.RecordId));
    return new Records
    {
      TotalCount = query.Count(),
      Items = [.. query
        .OrderByDescending(r => r.Date)
        .ThenBy(r => r.Title)
        .Skip(skip)
        .Take(take)
        .Select(r => new { r.RecordId, r.Title, r.TrackNumber, Artist = r.Artist != null ? r.Artist.Name : null, r.Date, r.Duration, r.Bitrate, Album = r.Album != null ? r.Album.AlbumName : string.Empty, Genre = r.Genre != null ? r.Genre.Name : string.Empty, Language = r.Language != null ? r.Language.Name : string.Empty, r.Checksum, r.Cover, r.Locked, r.OwnerInstance })
        .AsEnumerable()
        .Select(r => new Record(r.RecordId, r.Title, r.TrackNumber, r.Artist, r.Date, r.Duration, r.Bitrate ?? 0, [], r.Album, r.Genre, r.Language, r.Checksum, r.Cover ?? string.Empty, r.Locked, r.OwnerInstance))],
    };
  }

  private static StatisticsKpis Kpis(ApplicationDBContext context, StatisticsPeriod period, int catalogue)
  {
    var records = RecordCounts(context, period);
    var livestreams = LivestreamCounts(context, period);
    var cells = MonthCells(context, period);
    var earlier = EarlierRecords(context, period.From);
    return new StatisticsKpis
    {
      Plays = records.Sum(c => c.Plays),
      CompletedPlays = records.Sum(c => c.Completed),
      Skips = records.Sum(c => c.Skips),
      ListenedSeconds = records.Sum(c => c.Seconds),
      LivestreamStarts = livestreams.Sum(c => c.Plays),
      LivestreamSeconds = livestreams.Sum(c => c.Seconds),
      DistinctRecords = records.Count(c => c.Plays > 0),
      CatalogueRecords = catalogue,
      AverageActiveListeners = Average(cells.Sum(c => c.SumActiveListeners), cells.Sum(c => c.ListeningDays)),
      TopTenPlays = records.OrderByDescending(c => c.Plays).Take(10).Sum(c => c.Plays),
      DiscoveredRecords = earlier.Count == 0 ? null : CountExisting(context, records.Where(c => c.Plays > 0 && !earlier.Contains(c.Id)).Select(c => c.Id)),
    };
  }

  /// <summary>
  /// Returns the period before with the same length.
  /// </summary>
  private static StatisticsPeriod Previous(StatisticsPeriod period) => period.Yearly
    ? new StatisticsPeriod { Yearly = true, From = period.From.AddYears(period.From.Year - period.To.Year - 1), To = period.From.AddYears(-1) }
    : new StatisticsPeriod { From = period.From.AddDays(period.From.DayNumber - period.To.DayNumber - 1), To = period.From.AddDays(-1) };

  /// <summary>
  /// Returns the ids of the records with counters before the day. Daily counters of a rolled up year are deleted before the kept
  /// ones, so records whose yearly plays of the year of the day exceed their kept daily plays of that year were played before the
  /// day, if the day is kept.
  /// </summary>
  private static HashSet<Guid> EarlierRecords(ApplicationDBContext context, DateOnly before)
  {
    var earlier = context.StatsRecordYearly.Where(s => s.Year < before.Year).Select(s => s.RecordId)
      .Union(context.StatsRecordDaily.Where(s => s.Day < before).Select(s => s.RecordId));
    var yearStart = new DateOnly(before.Year, 1, 1);
    if (before > yearStart)
    {
      var yearEnd = new DateOnly(before.Year, 12, 31);
      earlier = earlier.Union(context.StatsRecordYearly
        .Where(s => s.Year == before.Year)
        .Where(s => s.Plays > context.StatsRecordDaily.Where(d => d.RecordId == s.RecordId && d.Day >= yearStart && d.Day <= yearEnd).Sum(d => d.Plays))
        .Select(s => s.RecordId));
    }

    return [.. earlier];
  }

  /// <summary>
  /// Returns how many of the records still exist.
  /// </summary>
  private static int CountExisting(ApplicationDBContext context, IEnumerable<Guid> ids)
  {
    var list = ids.ToList();
    return list.Count == 0 ? 0 : context.Records.Count(r => list.Contains(r.RecordId));
  }

  private static double Average(long sum, long count) => count == 0 ? 0 : (double)sum / count;
}
