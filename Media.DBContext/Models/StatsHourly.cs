using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Counters of all plays started in one hour.
/// </summary>
[Table("stats_hourly")]
public class StatsHourly
{
  /// <summary>
  /// Start of the hour in UTC.
  /// </summary>
  public DateTime HourUtc { get; set; }

  /// <summary>
  /// Number of plays of records and starts of livestreams.
  /// </summary>
  public int Plays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Number of different clients, which reported plays in this hour.
  /// </summary>
  public int Listeners { get; set; }
}
