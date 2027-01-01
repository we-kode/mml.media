using Media.Application.Types.Ai;
using System;

namespace Media.Application.Models.Ai;

/// <summary>
/// The pending AI processing of a record.
/// </summary>
public class AiJob
{
  /// <summary>The processed record.</summary>
  public Guid RecordId { get; set; }

  /// <summary>The title of the record.</summary>
  public string Title { get; set; } = string.Empty;

  /// <summary>The next step.</summary>
  public AiJobStep Step { get; set; }

  /// <summary>Whether a transcript edited by an admin is replaced.</summary>
  public bool Force { get; set; }

  /// <summary>The outline of the whole recording kept between the steps.</summary>
  public string? Outline { get; set; }

  /// <summary>Number of failed attempts.</summary>
  public int Attempts { get; set; }

  /// <summary>Date when the job is processed next.</summary>
  public DateTime NextAttemptAt { get; set; }

  /// <summary>The last error or null.</summary>
  public string? LastError { get; set; }

  /// <summary>Whether the job failed finally.</summary>
  public bool Failed { get; set; }

  /// <summary>Whether the job is processed right now.</summary>
  public bool Running { get; set; }

  /// <summary>Progress of a running job over all its steps from 0 to 1, otherwise null.</summary>
  public double? Progress { get; set; }

  /// <summary>Date when the job was created.</summary>
  public DateTime CreatedAt { get; set; }
}
