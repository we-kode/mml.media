using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Summed counters of a livestream in one year.
/// </summary>
[Table("stats_livestream_yearly")]
public class StatsLivestreamYearly
{
  /// <summary>
  /// Year in the time zone of the server.
  /// </summary>
  public int Year { get; set; }

  /// <summary>
  /// Id of the livestream.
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
}
