using Media.Application.Models.Library;
using System;
using System.Collections.Generic;

namespace Media.Application.Models.Evaluation;

/// <summary>
/// Plays of the most played genres per week, month or year of a period.
/// </summary>
public class StatisticsGenreTrend
{
  /// <summary>
  /// First day of each week, month or year of the period.
  /// </summary>
  public IList<DateOnly> Buckets { get; set; } = [];

  /// <summary>
  /// Plays of all records per bucket.
  /// </summary>
  public IList<long> Totals { get; set; } = [];

  /// <summary>
  /// The most played genres, the most played first.
  /// </summary>
  public IList<StatisticsGenreSeries> Genres { get; set; } = [];
}
