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

  /// <summary>
  /// Minutes the livestream was started.
  /// </summary>
  public int EnabledMinutes { get; set; }

  /// <summary>
  /// Minutes the livestream could be played, because it was online or on standby.
  /// </summary>
  public int OnlineMinutes { get; set; }

  /// <summary>
  /// Sum of the sampled listening clients, so listened minutes.
  /// </summary>
  public long ListenerMinutes { get; set; }

  /// <summary>
  /// Sum of the sampled listening clients with HLS instead of WebRTC.
  /// </summary>
  public long FallbackMinutes { get; set; }

  /// <summary>
  /// Highest number of listening clients of a sample.
  /// </summary>
  public int PeakListeners { get; set; }

  /// <summary>
  /// Days on which the livestream was started.
  /// </summary>
  public int EnabledDays { get; set; }

  /// <summary>
  /// Sum of the different clients of all days, which listened to the livestream.
  /// </summary>
  public long ClientDays { get; set; }
}
