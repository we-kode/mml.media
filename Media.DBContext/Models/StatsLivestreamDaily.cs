using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Counters of a livestream on one day.
/// </summary>
[Table("stats_livestream_daily")]
public class StatsLivestreamDaily
{
  /// <summary>
  /// Day in the time zone of the server.
  /// </summary>
  public DateOnly Day { get; set; }

  /// <summary>
  /// Id of the livestream. Not a foreign key, so counters of deleted livestreams remain.
  /// </summary>
  public Guid LivestreamId { get; set; }

  /// <summary>
  /// Number of times the livestream was started.
  /// </summary>
  public int Starts { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Number of different clients, which listened to the livestream on the day. Admins are not counted.
  /// </summary>
  public int Clients { get; set; }
}
