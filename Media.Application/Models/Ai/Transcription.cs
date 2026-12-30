using Media.Application.Models.Library;
using System.Collections.Generic;

namespace Media.Application.Models.Ai;

/// <summary>
/// Result of the transcription of an audio file.
/// </summary>
public class Transcription
{
  /// <summary>The transcribed text.</summary>
  public string Text { get; set; } = string.Empty;

  /// <summary>Codes or names of the languages the API detected. Empty if the API returns none.</summary>
  public IList<string> Languages { get; set; } = [];

  /// <summary>Mean logarithmic probability of the text or null if the API returns none. Values near 0 are certain.</summary>
  public double? Certainty { get; set; }

  /// <summary>Parts of the text with their times in the audio file. Empty if the API returns no times.</summary>
  public IList<TranscriptSegment> Segments { get; set; } = [];
}
