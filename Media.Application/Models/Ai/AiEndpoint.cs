namespace Media.Application.Models.Ai;

/// <summary>
/// An OpenAI compatible API.
/// </summary>
/// <param name="Url">The base URL of the API.</param>
/// <param name="Model">The model used.</param>
/// <param name="Key">The API key or null if the API needs none.</param>
public record AiEndpoint(string Url, string Model, string? Key)
{
  /// <summary>
  /// Returns whether URL and model are set.
  /// </summary>
  public bool IsConfigured => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(Model);
}
