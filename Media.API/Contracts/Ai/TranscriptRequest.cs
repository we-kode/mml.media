using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request of an admin to change or create the transcript of a record.
/// </summary>
public class TranscriptRequest
{
  /// <summary>The text as transcribed.</summary>
  [Required(AllowEmptyStrings = true)]
  [MaxLength(MaxLength)]
  public string RawText { get; set; } = string.Empty;

  /// <summary>The prepared text or null.</summary>
  [MaxLength(MaxLength)]
  public string? PreparedText { get; set; }

  /// <summary>Maximum length of each text in characters.</summary>
  public const int MaxLength = 1_000_000;
}
