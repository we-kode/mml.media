using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Counters of one day, which do not belong to a record.
/// </summary>
[Table("stats_daily")]
public class StatsDaily
{
  /// <summary>
  /// Day in the time zone of the server.
  /// </summary>
  public DateOnly Day { get; set; }

  /// <summary>
  /// Number of different clients, which streamed records or listened to livestreams on this day.
  /// </summary>
  public int ActiveListeners { get; set; }

  /// <summary>
  /// Number of different clients, which listened to livestreams on this day.
  /// </summary>
  public int LivestreamListeners { get; set; }
}
