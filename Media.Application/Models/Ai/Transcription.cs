using System.Collections.Generic;

namespace Media.Application.Models.Ai;

/// <summary>
/// Result of the transcription of an audio file.
/// </summary>
public class Transcription
{
  /// <summary>The transcribed text.</summary>
  public string Text { get; set; } = string.Empty;

  /// <summary>Parts of the text with their times in the audio file. Empty if the API returns no times.</summary>
  public IList<TranscriptSegment> Segments { get; set; } = [];
}
