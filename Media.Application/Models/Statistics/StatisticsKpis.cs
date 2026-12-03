namespace Media.Application.Models.Statistics;

/// <summary>
/// Key figures of the listening statistics in a period.
/// </summary>
public class StatisticsKpis
{
  /// <summary>
  /// Number of plays of records.
  /// </summary>
  public long Plays { get; set; }

  /// <summary>
  /// Number of plays which reached the end of the record.
  /// </summary>
  public long CompletedPlays { get; set; }

  /// <summary>
  /// Number of skipped plays.
  /// </summary>
  public long Skips { get; set; }

  /// <summary>
  /// Listened time of records in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Number of times livestreams were started.
  /// </summary>
  public long LivestreamStarts { get; set; }

  /// <summary>
  /// Listened time of livestreams in seconds.
  /// </summary>
  public long LivestreamSeconds { get; set; }

  /// <summary>
  /// Number of different records played.
  /// </summary>
  public int DistinctRecords { get; set; }

  /// <summary>
  /// Number of records currently available.
  /// </summary>
  public int CatalogueRecords { get; set; }

  /// <summary>
  /// Average number of different listeners per day with plays.
  /// </summary>
  public double AverageActiveListeners { get; set; }

  /// <summary>
  /// Number of plays of the ten most played records.
  /// </summary>
  public long TopTenPlays { get; set; }

  /// <summary>
  /// Number of records played for the first time since counters exist, or null if no counters exist before the period.
  /// </summary>
  public int? DiscoveredRecords { get; set; }
}
