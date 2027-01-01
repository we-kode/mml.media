using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Summed counters of one weekday and hour (UTC) in one year.
/// </summary>
[Table("stats_heatmap_yearly")]
public class StatsHeatmapYearly
{
  /// <summary>
  /// Year in the time zone of the server.
  /// </summary>
  public int Year { get; set; }

  /// <summary>
  /// Weekday in UTC, 0 is sunday.
  /// </summary>
  public int Weekday { get; set; }

  /// <summary>
  /// Hour of the day in UTC.
  /// </summary>
  public int Hour { get; set; }

  /// <summary>
  /// Number of plays.
  /// </summary>
  public int Plays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Sum of the listeners of all hours of this weekday and hour.
  /// </summary>
  public long SumListeners { get; set; }

  /// <summary>
  /// Number of hours of this weekday and hour in the year with plays or listeners.
  /// </summary>
  public int ListeningHours { get; set; }

  /// <summary>
  /// Sum of the livestream listeners of all hours of this weekday and hour.
  /// </summary>
  public long SumLivestreamListeners { get; set; }

  /// <summary>
  /// Number of hours of this weekday and hour in the year with livestream listeners.
  /// </summary>
  public int LivestreamHours { get; set; }
}
