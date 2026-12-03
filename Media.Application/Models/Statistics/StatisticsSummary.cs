namespace Media.Application.Models.Statistics;

/// <summary>
/// Key figures of a period and of the period before with the same length.
/// </summary>
public class StatisticsSummary
{
  /// <summary>
  /// Key figures of the requested period.
  /// </summary>
  public StatisticsKpis Current { get; set; } = new();

  /// <summary>
  /// Key figures of the period before.
  /// </summary>
  public StatisticsKpis Previous { get; set; } = new();
}
