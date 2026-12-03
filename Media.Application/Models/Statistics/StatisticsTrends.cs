using System.Collections.Generic;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Entries whose plays changed most compared to the period before with the same length.
/// </summary>
public class StatisticsTrends
{
  /// <summary>
  /// Entries with more plays than before, the largest increase first.
  /// </summary>
  public IList<StatisticsTopItem> Rising { get; set; } = [];

  /// <summary>
  /// Entries with fewer plays than before, the largest decrease first.
  /// </summary>
  public IList<StatisticsTopItem> Falling { get; set; } = [];
}
