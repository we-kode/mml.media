using System;
using System.Collections.Generic;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Usage of a livestream in a period, sampled every minute.
/// </summary>
public class StatisticsLivestreamUsage
{
  /// <summary>
  /// Id of the livestream.
  /// </summary>
  public Guid Id { get; set; }

  /// <summary>
  /// Title of the livestream, null if it was deleted.
  /// </summary>
  public string? Name { get; set; }

  /// <summary>
  /// Highest number of clients listening at the same time.
  /// </summary>
  public int PeakListeners { get; set; }

  /// <summary>
  /// Average number of clients listening at the same time, while the livestream could be played.
  /// </summary>
  public double AverageListeners { get; set; }

  /// <summary>
  /// Share of the listened time with HLS instead of WebRTC, between 0 and 1.
  /// </summary>
  public double FallbackShare { get; set; }

  /// <summary>
  /// Average number of different clients per day, on which the livestream was started.
  /// </summary>
  public double AverageClientsPerDay { get; set; }

  /// <summary>
  /// Average listened minutes of a client per day.
  /// </summary>
  public double AverageMinutesPerClient { get; set; }

  /// <summary>
  /// Share of the started time, in which the livestream could be played, between 0 and 1.
  /// </summary>
  public double Availability { get; set; }

  /// <summary>
  /// Listening clients per hour in periods of up to two days, otherwise per day. Empty in yearly periods.
  /// </summary>
  public IList<StatisticsLivestreamPoint> Points { get; set; } = [];
}
