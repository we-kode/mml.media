using Media.Application.Constants.Evaluation;
using Media.Application.Models.Evaluation;
using Media.Application.Models.Livestreaming;
using Media.Application.Models.Recordings;
using Media.Application.Types.Evaluation;
using System;
using System.Collections.Generic;

namespace Media.Application.Contracts.Repositories.Evaluation;

/// <summary>
/// Evaluates the anonymous listening statistics.
/// </summary>
public interface IStatisticsEvaluationRepository
{
  /// <summary>
  /// Returns the first day with daily counters and the first year with counters, each null if none exist.
  /// </summary>
  (DateOnly? FirstDay, int? FirstYear) Range();

  /// <summary>
  /// Returns the usage of all livestreams with counters in the period, ordered by name.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  IList<StatisticsLivestreamUsage> Livestreams(StatisticsPeriod period);

  /// <summary>
  /// Returns the key figures of the period and of the period before.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  StatisticsSummary Summary(StatisticsPeriod period);

  /// <summary>
  /// Returns the entries with the most plays, listened time or the highest share of skipped plays.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="dimension">What the plays are grouped by.</param>
  /// <param name="metric">What the entries are ranked by.</param>
  /// <param name="take">Maximum number of entries.</param>
  IList<StatisticsTopItem> Top(StatisticsPeriod period, StatisticsDimension dimension, StatisticsMetric metric, int take);

  /// <summary>
  /// Returns the entries whose plays increased or decreased most compared to the period before with the same length. Unknown or
  /// deleted entries are left out.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="dimension">What the plays are grouped by.</param>
  /// <param name="take">Maximum number of rising and of falling entries.</param>
  StatisticsTrends Trends(StatisticsPeriod period, StatisticsDimension dimension, int take);

  /// <summary>
  /// Returns the records played in the period, which were never played before since counters exist, the most played first.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="take">Maximum number of records.</param>
  IList<StatisticsTopItem> Discovered(StatisticsPeriod period, int take);

  /// <summary>
  /// Returns the plays of the most played genres per week in periods up to <see cref="StatisticsLimits.WeeklyGenreDays"/> days, per month in longer
  /// periods and per year in yearly periods.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="take">Maximum number of genres.</param>
  StatisticsGenreTrend GenreTrend(StatisticsPeriod period, int take);

  /// <summary>
  /// Returns the cells of a heatmap. Cells without plays are left out.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="layout">Rows and columns of the heatmap.</param>
  /// <param name="utcOffsetMinutes">Offset of the viewer's time zone to UTC, used for the hours of the day.</param>
  IList<StatisticsHeatmapCell> Heatmap(StatisticsPeriod period, HeatmapLayout layout, int utcOffsetMinutes);

  /// <summary>
  /// Returns the counters per day or, in yearly periods, per year.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  IList<StatisticsTimelinePoint> Timeline(StatisticsPeriod period);

  /// <summary>
  /// Returns the records which were not played in the period, newest first.
  /// </summary>
  /// <param name="period">The evaluated period.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  Records Unplayed(StatisticsPeriod period, int skip, int take);
}
