using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// An entry of a top list.
/// </summary>
public class StatisticsTopItem
{
  /// <summary>
  /// Id of the record, artist, album, genre, language or livestream. Null for title groups and unknown or deleted entries.
  /// </summary>
  public Guid? Id { get; set; }

  /// <summary>
  /// Name of the entry or null if it is unknown or was deleted.
  /// </summary>
  public string? Name { get; set; }

  /// <summary>
  /// Additional information like the artist of a record.
  /// </summary>
  public string? Detail { get; set; }

  /// <summary>
  /// Number of plays.
  /// </summary>
  public long Plays { get; set; }

  /// <summary>
  /// Number of plays, which reached the end of the record.
  /// </summary>
  public long CompletedPlays { get; set; }

  /// <summary>
  /// Number of skipped plays.
  /// </summary>
  public long Skips { get; set; }

  /// <summary>
  /// Number of plays in the period before with the same length. Only set in trends.
  /// </summary>
  public long PreviousPlays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Number of different records of a title group.
  /// </summary>
  public int Variants { get; set; }
}
