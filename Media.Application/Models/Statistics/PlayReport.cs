using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// A finished play reported by a client.
/// </summary>
public class PlayReport
{
  /// <summary>
  /// Id of the played record or null if a livestream was played.
  /// </summary>
  public Guid? RecordId { get; set; }

  /// <summary>
  /// Id of the played livestream or null if a record was played.
  /// </summary>
  public Guid? LivestreamId { get; set; }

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
