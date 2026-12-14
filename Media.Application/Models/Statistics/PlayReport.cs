using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// A finished play reported by a client.
/// </summary>
public class PlayReport
{
  /// <summary>
  /// Id of the played record.
  /// </summary>
  public Guid RecordId { get; set; }

  /// <summary>
  /// Time in UTC when the play started.
  /// </summary>
  public DateTime StartedAt { get; set; }

  /// <summary>
  /// Listened time in seconds without pauses.
  /// </summary>
  public int ListenedSeconds { get; set; }

  /// <summary>
  /// Whether the record was played to the end.
  /// </summary>
  public bool Completed { get; set; }

  /// <summary>
  /// Whether the record was skipped.
  /// </summary>
  public bool Skipped { get; set; }
}
