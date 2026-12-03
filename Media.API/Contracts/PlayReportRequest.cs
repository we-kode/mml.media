using Media.Application.Constants;
using System;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts;

/// <summary>
/// A finished play of a streamed record or livestream reported by a client.
/// </summary>
public class PlayReportRequest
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
  [Required]
  public DateTime StartedAt { get; set; }

  /// <summary>
  /// Listened time in seconds without pauses.
  /// </summary>
  [Range(0, StatisticsLimits.MaxListenedSeconds)]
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
