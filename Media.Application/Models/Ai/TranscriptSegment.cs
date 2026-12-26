namespace Media.Application.Models.Ai;

/// <summary>
/// A part of the raw transcript with the time it is spoken in the record.
/// </summary>
public class TranscriptSegment
{
  /// <summary>Seconds from the start of the record to the start of the part.</summary>
  public double Start { get; set; }

  /// <summary>Seconds from the start of the record to the end of the part.</summary>
  public double End { get; set; }

  /// <summary>The spoken text.</summary>
  public string Text { get; set; } = string.Empty;
}
