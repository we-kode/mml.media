using Media.Application.Types.Ai;
using System.Collections.Generic;

namespace Media.API.Contracts.Ai;

/// <summary>
/// The settings of the AI processing. API keys are never returned, only whether they are set.
/// </summary>
public class AiSettingsResponse
{
  /// <summary>Whether the AI processing is enabled.</summary>
  public bool Enabled { get; set; }

  /// <summary>Whether titles are generated for records titled by their file name.</summary>
  public bool TitleGeneration { get; set; }

  /// <summary>
  /// Whether one record is transcribed while another one is prepared. Only useful if transcription and chat model do not share
  /// one GPU.
  /// </summary>
  public bool ParallelProcessing { get; set; }

  /// <summary>
  /// Whether all due records are transcribed first, then prepared, then titled and then embedded, so a local server switches its
  /// models less often.
  /// </summary>
  public bool StagedProcessing { get; set; }

  /// <summary>Base URL of the API, which is used with its key for all models without an own base URL.</summary>
  public string SharedEndpoint { get; set; } = string.Empty;

  /// <summary>Whether an API key of the shared API is stored.</summary>
  public bool HasSharedKey { get; set; }

  /// <summary>Base URL of the transcription API.</summary>
  public string TranscriptionEndpoint { get; set; } = string.Empty;

  /// <summary>The transcription model.</summary>
  public string TranscriptionModel { get; set; } = string.Empty;

  /// <summary>Whether an API key of the transcription API is stored.</summary>
  public bool HasTranscriptionKey { get; set; }

  /// <summary>Optional language code of the recordings.</summary>
  public string? TranscriptionLanguage { get; set; }

  /// <summary>Base URL of the chat API.</summary>
  public string ChatEndpoint { get; set; } = string.Empty;

  /// <summary>The chat model.</summary>
  public string ChatModel { get; set; } = string.Empty;

  /// <summary>Whether an API key of the chat API is stored.</summary>
  public bool HasChatKey { get; set; }

  /// <summary>The context window of the chat model in tokens.</summary>
  public int ContextTokens { get; set; }

  /// <summary>How the reasoning is configured in chat requests.</summary>
  public AiReasoningMode ReasoningMode { get; set; }

  /// <summary>The reasoning effort level.</summary>
  public string ReasoningEffort { get; set; } = string.Empty;

  /// <summary>The selectable reasoning effort levels.</summary>
  public IReadOnlyList<string> ReasoningEfforts { get; set; } = [];

  /// <summary>Whether thinking is switched on.</summary>
  public bool ReasoningEnabled { get; set; }

  /// <summary>Base URL of the embedding API.</summary>
  public string EmbeddingEndpoint { get; set; } = string.Empty;

  /// <summary>The embedding model.</summary>
  public string EmbeddingModel { get; set; } = string.Empty;

  /// <summary>Whether an API key of the embedding API is stored.</summary>
  public bool HasEmbeddingKey { get; set; }

  /// <summary>The base URL of the image API.</summary>
  public string ImageEndpoint { get; set; } = string.Empty;

  /// <summary>The image model.</summary>
  public string ImageModel { get; set; } = string.Empty;

  /// <summary>Whether a key of the image API is stored.</summary>
  public bool HasImageKey { get; set; }

  /// <summary>Minimum cosine similarity of semantic search hits.</summary>
  public double SemanticThreshold { get; set; }

  /// <summary>Whether the database supports the semantic search.</summary>
  public bool VectorStoreAvailable { get; set; }
}
