using Media.Application.Types.Ai;

namespace Media.Application.Models.Ai;

/// <summary>
/// The current settings of the AI processing with decrypted API keys. Never returned to clients.
/// </summary>
public class AiConfiguration
{
  /// <summary>Whether the AI processing is enabled.</summary>
  public bool Enabled { get; set; }

  /// <summary>Whether titles are generated for records titled by their file name.</summary>
  public bool TitleGeneration { get; set; }

  /// <summary>Whether one record is transcribed while another one is prepared.</summary>
  public bool ParallelProcessing { get; set; }

  /// <summary>Whether all due records are transcribed first, then prepared, then titled and then embedded.</summary>
  public bool StagedProcessing { get; set; }

  /// <summary>The API without model, which is used for all models without an own API.</summary>
  public AiEndpoint Shared { get; set; } = new(string.Empty, string.Empty, null);

  /// <summary>The transcription API.</summary>
  public AiEndpoint Transcription { get; set; } = new(string.Empty, string.Empty, null);

  /// <summary>The optional language hint of the transcription.</summary>
  public string? TranscriptionLanguage { get; set; }

  /// <summary>The chat API, which prepares the texts and generates titles.</summary>
  public AiEndpoint Chat { get; set; } = new(string.Empty, string.Empty, null);

  /// <summary>The context window of the chat model in tokens.</summary>
  public int ContextTokens { get; set; } = AiSettings.DefaultContextTokens;

  /// <summary>How the reasoning is configured in chat requests.</summary>
  public AiReasoningMode ReasoningMode { get; set; }

  /// <summary>The reasoning effort level, used with <see cref="AiReasoningMode.Effort"/>.</summary>
  public string ReasoningEffort { get; set; } = AiSettings.DefaultReasoningEffort;

  /// <summary>Whether thinking is switched on, used with <see cref="AiReasoningMode.Toggle"/>.</summary>
  public bool ReasoningEnabled { get; set; }

  /// <summary>The embedding API for the semantic search.</summary>
  public AiEndpoint Embedding { get; set; } = new(string.Empty, string.Empty, null);

  /// <summary>The optional image API, which creates covers. Without it the chat API designs them.</summary>
  public AiEndpoint Image { get; set; } = new(string.Empty, string.Empty, null);

  /// <summary>Minimum cosine similarity of semantic search hits.</summary>
  public double SemanticThreshold { get; set; } = AiSettings.DefaultSemanticThreshold;

  /// <summary>
  /// Uses URL and key of the shared API for all APIs without URL. Their models are kept.
  /// </summary>
  /// <returns>This configuration.</returns>
  public AiConfiguration ApplySharedApi()
  {
    AiEndpoint Resolve(AiEndpoint own) => string.IsNullOrWhiteSpace(own.Url) ? Shared with { Model = own.Model } : own;

    Transcription = Resolve(Transcription);
    Chat = Resolve(Chat);
    Embedding = Resolve(Embedding);
    Image = Resolve(Image);
    return this;
  }
}
