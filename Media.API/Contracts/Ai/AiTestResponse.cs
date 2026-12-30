namespace Media.API.Contracts.Ai;

/// <summary>
/// Result of a connection test of an AI API.
/// </summary>
public class AiTestResponse
{
  /// <summary>Whether the API answered successfully.</summary>
  public bool Success { get; set; }

  /// <summary>The error or null.</summary>
  public string? Message { get; set; }

  /// <summary>The HTTP status code of a failed answer, e.g. 429 if the provider limits the requests, or null.</summary>
  public int? StatusCode { get; set; }
}
