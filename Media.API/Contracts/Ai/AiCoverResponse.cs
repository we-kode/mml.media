namespace Media.API.Contracts.Ai;

/// <summary>
/// A cover created by the AI.
/// </summary>
public class AiCoverResponse
{
  /// <summary>Whether the AI answered.</summary>
  public bool Success { get; set; }

  /// <summary>The image as JPEG or PNG or null, if there is an error.</summary>
  public byte[]? Image { get; set; }

  /// <summary>The error or null.</summary>
  public string? Message { get; set; }
}
