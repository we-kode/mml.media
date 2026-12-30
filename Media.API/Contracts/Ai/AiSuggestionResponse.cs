namespace Media.API.Contracts.Ai;

/// <summary>
/// A value suggested by the AI.
/// </summary>
public class AiSuggestionResponse
{
  /// <summary>Whether the AI answered.</summary>
  public bool Success { get; set; }

  /// <summary>The suggested value or null if the content is not recognisable.</summary>
  public string? Value { get; set; }

  /// <summary>The error or null.</summary>
  public string? Message { get; set; }
}
