namespace Media.Application.Models.Ai;

/// <summary>
/// Availability of the AI features.
/// </summary>
public class AiStatus
{
  /// <summary>
  /// Whether the AI processing is enabled.
  /// </summary>
  public bool Enabled { get; set; }

  /// <summary>
  /// Whether the semantic search is available, which needs the database extension pgvector and a configured embedding API.
  /// </summary>
  public bool SemanticSearch { get; set; }

  /// <summary>
  /// Whether covers can be created, which needs a configured image API.
  /// </summary>
  public bool CoverDesign { get; set; }

  /// <summary>
  /// Whether the database supports the semantic search.
  /// </summary>
  public bool VectorStoreAvailable { get; set; }
}
