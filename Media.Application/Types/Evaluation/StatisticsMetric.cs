namespace Media.Application.Types.Evaluation;

/// <summary>
/// Metrics the listening statistics can be ranked by.
/// </summary>
public enum StatisticsMetric
{
  /// <summary>
  /// Ranks by the number of plays.
  /// </summary>
  Plays = 1,

  /// <summary>
  /// Ranks by the listened time.
  /// </summary>
  Time = 2,

  /// <summary>
  /// Ranks by the share of skipped plays. Only entries with skips and a minimum number of plays are ranked.
  /// </summary>
  SkipRate = 3,
}
