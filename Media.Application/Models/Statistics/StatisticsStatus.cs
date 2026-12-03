using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// State and settings of the listening statistics.
/// </summary>
public class StatisticsStatus
{
  /// <summary>
  /// Whether plays are recorded.
  /// </summary>
  public bool Enabled { get; set; }

  /// <summary>
  /// Days the daily counters are kept.
  /// </summary>
  public int RetentionDays { get; set; }

  /// <summary>
  /// Years the yearly counters are kept.
  /// </summary>
  public int Years { get; set; }

  /// <summary>
  /// First day with daily counters or null if none exist.
  /// </summary>
  public DateOnly? FirstDay { get; set; }

  /// <summary>
  /// First year with counters or null if none exist.
  /// </summary>
  public int? FirstYear { get; set; }
}
