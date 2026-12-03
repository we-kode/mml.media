using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// The period statistics are evaluated for.
/// </summary>
public class StatisticsPeriod
{
  /// <summary>
  /// First day of the period. In yearly periods only the year is used.
  /// </summary>
  public DateOnly From { get; set; }

  /// <summary>
  /// Last day of the period. In yearly periods only the year is used.
  /// </summary>
  public DateOnly To { get; set; }

  /// <summary>
  /// Whether whole years are evaluated, which includes the summed counters of past years.
  /// </summary>
  public bool Yearly { get; set; }
}
