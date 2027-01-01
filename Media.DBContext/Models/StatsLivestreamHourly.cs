using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Counters of a livestream in one hour, sampled every minute. No client is stored.
/// </summary>
[Table("stats_livestream_hourly")]
public class StatsLivestreamHourly
{
  /// <summary>
  /// Start of the hour in UTC.
  /// </summary>
  public DateTime HourUtc { get; set; }

  /// <summary>
  /// Id of the livestream. Not a foreign key, so counters of deleted livestreams remain.
  /// </summary>
  public Guid LivestreamId { get; set; }

  /// <summary>
  /// Minutes the livestream was started.
  /// </summary>
  public int EnabledMinutes { get; set; }

  /// <summary>
  /// Minutes the livestream could be played, because it was online or on standby.
  /// </summary>
  public int OnlineMinutes { get; set; }

  /// <summary>
  /// Sum of the listening clients of all samples, so listened minutes.
  /// </summary>
  public long ListenerMinutes { get; set; }

  /// <summary>
  /// Sum of the listening clients with HLS instead of WebRTC of all samples.
  /// </summary>
  public long FallbackMinutes { get; set; }

  /// <summary>
  /// Highest number of listening clients of a sample.
  /// </summary>
  public int PeakListeners { get; set; }

  /// <summary>
  /// Number of different clients, which listened in the hour. Admins are not counted.
  /// </summary>
  public int Clients { get; set; }
}
