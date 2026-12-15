using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Counters of a livestream in one hour, sampled every minute. No client is stored.
/// </summary>
/// <param name="HourUtc">Start of the hour in UTC.</param>
/// <param name="LivestreamId">Id of the livestream.</param>
public record LivestreamHourCounts(DateTime HourUtc, Guid LivestreamId)
{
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

  /// <summary>
  /// Adds the counters of other counts of the same hour and livestream.
  /// </summary>
  /// <param name="other">The other counts.</param>
  public void Add(LivestreamHourCounts other)
  {
    EnabledMinutes += other.EnabledMinutes;
    OnlineMinutes += other.OnlineMinutes;
    ListenerMinutes += other.ListenerMinutes;
    FallbackMinutes += other.FallbackMinutes;
    PeakListeners = Math.Max(PeakListeners, other.PeakListeners);
    Clients = Math.Max(Clients, other.Clients);
  }
}
