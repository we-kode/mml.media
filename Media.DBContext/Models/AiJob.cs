using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Represents the pending AI processing of a record. It is removed when the processing is done or the record is removed.
/// </summary>
[Table("ai_jobs")]
public class AiJob
{
  /// <summary>
  /// Primary key and foreign key to the processed record. A record has at most one job.
  /// </summary>
  [Key]
  public Guid RecordId { get; set; }
  public Record Record { get; set; } = null!;

  /// <summary>
  /// The next step of the processing.
  /// </summary>
  public int Step { get; set; }

  /// <summary>
  /// Indicates whether a transcript edited by an admin is replaced.
  /// </summary>
  public bool Force { get; set; }

  /// <summary>
  /// The outline of the whole recording, which is kept between the steps.
  /// </summary>
  public string? Outline { get; set; }

  /// <summary>
  /// Number of failed attempts.
  /// </summary>
  public int Attempts { get; set; }

  /// <summary>
  /// Date when the job is processed next.
  /// </summary>
  public DateTime NextAttemptAt { get; set; }

  /// <summary>
  /// The last error message if available.
  /// </summary>
  public string? LastError { get; set; }

  /// <summary>
  /// Indicates whether the job failed finally.
  /// </summary>
  public bool Failed { get; set; }

  /// <summary>
  /// Date when the job was created.
  /// </summary>
  public DateTime CreatedAt { get; set; }
}
