using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Summed counters of one month and weekday in one year.
/// </summary>
[Table("stats_month_yearly")]
public class StatsMonthYearly
{
  /// <summary>
  /// Year in the time zone of the server.
  /// </summary>
  public int Year { get; set; }

  /// <summary>
  /// Month, 1 is january.
  /// </summary>
  public int Month { get; set; }

  /// <summary>
  /// Weekday, 0 is sunday.
  /// </summary>
  public int Weekday { get; set; }

  /// <summary>
  /// Number of plays.
  /// </summary>
  public int Plays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Sum of the daily active listeners of all days of this month and weekday.
  /// </summary>
  public long SumActiveListeners { get; set; }

  /// <summary>
  /// Number of days of this month and weekday with plays or listeners.
  /// </summary>
  public int ListeningDays { get; set; }

  /// <summary>
  /// Sum of the daily livestream listeners of all days of this month and weekday.
  /// </summary>
  public long SumLivestreamListeners { get; set; }

  /// <summary>
  /// Number of days of this month and weekday with livestream listeners.
  /// </summary>
  public int LivestreamDays { get; set; }
}
