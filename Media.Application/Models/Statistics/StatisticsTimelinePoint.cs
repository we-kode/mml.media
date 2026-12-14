using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Counters of one day or, in yearly periods, of one year.
/// </summary>
public class StatisticsTimelinePoint
{
  /// <summary>
  /// The day or the first day of the year.
  /// </summary>
  public DateOnly Date { get; set; }

  /// <summary>
  /// Number of plays of records and starts of livestreams.
  /// </summary>
  public long Plays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Different listeners of the day or the average per day of the year.
  /// </summary>
  public double ActiveListeners { get; set; }

  /// <summary>
  /// Different livestream listeners of the day or the average per day of the year with livestream listeners.
  /// </summary>
  public double LivestreamListeners { get; set; }
}
