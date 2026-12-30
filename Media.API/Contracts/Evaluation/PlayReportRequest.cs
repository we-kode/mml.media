using Media.Application.Constants.Evaluation;
using System;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Evaluation;

/// <summary>
/// A finished play of a streamed record reported by a client. Livestreams are counted by the server itself.
/// </summary>
public class PlayReportRequest
{
  /// <summary>
  /// Id of the played record.
  /// </summary>
  public Guid? RecordId { get; set; }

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
