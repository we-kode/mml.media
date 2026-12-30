using System.Collections.Generic;

namespace Media.API.Contracts.Ai;

/// <summary>
/// The models offered by an AI API.
/// </summary>
public class AiModelsResponse
{
  /// <summary>Whether the API answered successfully.</summary>
  public bool Success { get; set; }

  /// <summary>The names of the models.</summary>
  public IList<string> Models { get; set; } = [];

  /// <summary>The error or null.</summary>
  public string? Message { get; set; }
}
