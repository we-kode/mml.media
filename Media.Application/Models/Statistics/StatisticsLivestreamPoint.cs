using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Listening clients of a livestream in one hour or on one day.
/// </summary>
public class StatisticsLivestreamPoint
{
  /// <summary>
  /// Start of the hour or of the day in the time zone of the server, in UTC.
  /// </summary>
  public DateTime StartUtc { get; set; }

  /// <summary>
  /// Highest number of clients listening at the same time.
  /// </summary>
  public int PeakListeners { get; set; }

  /// <summary>
  /// Average number of clients listening at the same time, while the livestream could be played.
  /// </summary>
  public double AverageListeners { get; set; }

  /// <summary>
  /// Number of different clients, which listened in the hour or on the day.
  /// </summary>
  public int Clients { get; set; }
}
