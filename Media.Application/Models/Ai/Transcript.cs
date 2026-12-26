using System;
using System.Collections.Generic;

namespace Media.Application.Models.Ai;

/// <summary>
/// The transcript of a record.
/// </summary>
public class Transcript
{
  /// <summary>The transcribed record.</summary>
  public Guid RecordId { get; set; }

  /// <summary>The text as returned by the transcription.</summary>
  public string RawText { get; set; } = string.Empty;

  /// <summary>The prepared text or null if the record was only transcribed.</summary>
  public string? PreparedText { get; set; }

  /// <summary>Parts of the raw text with the times they are spoken. Empty if unknown or the raw text was edited.</summary>
  public IList<TranscriptSegment> Segments { get; set; } = [];

  /// <summary>Name of the prompt the text was prepared with or null.</summary>
  public string? Prompt { get; set; }

  /// <summary>Date when the transcript was created.</summary>
  public DateTime CreatedAt { get; set; }

  /// <summary>Date of the last change by an admin or null.</summary>
  public DateTime? EditedAt { get; set; }

  /// <summary>Returns the prepared text or the raw text if not prepared.</summary>
  public string Text => string.IsNullOrWhiteSpace(PreparedText) ? RawText : PreparedText;
}
