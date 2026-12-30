using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request to store the settings of the AI processing. API keys are only changed when set: null keeps the stored key, an empty string removes it.
/// </summary>
public class AiSettingsRequest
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

  /// <summary>
  /// Base URL of the OpenAI compatible API, which is used with its key for all models without an own base URL. Null, as sent by older
  /// admin apps, keeps the stored one.
  /// </summary>
  public string? SharedEndpoint { get; set; }

  /// <summary>The API key of the shared API.</summary>
  public string? SharedKey { get; set; }

  /// <summary>Base URL of the OpenAI compatible transcription API.</summary>
  public string? TranscriptionEndpoint { get; set; }

  /// <summary>The transcription model.</summary>
  public string? TranscriptionModel { get; set; }

  /// <summary>The API key of the transcription API.</summary>
  public string? TranscriptionKey { get; set; }

  /// <summary>Optional language code of the recordings, e.g. "de".</summary>
  public string? TranscriptionLanguage { get; set; }

  /// <summary>Base URL of the OpenAI compatible chat API.</summary>
  public string? ChatEndpoint { get; set; }

  /// <summary>The chat model.</summary>
  public string? ChatModel { get; set; }

  /// <summary>The API key of the chat API.</summary>
  public string? ChatKey { get; set; }

  /// <summary>The context window of the chat model in tokens.</summary>
  [Range(AiSettings.MinContextTokens, AiSettings.MaxContextTokens)]
  public int ContextTokens { get; set; } = AiSettings.DefaultContextTokens;

  /// <summary>How the reasoning is configured in chat requests.</summary>
  [EnumDataType(typeof(AiReasoningMode))]
  public AiReasoningMode ReasoningMode { get; set; }

  /// <summary>The reasoning effort level, one of <see cref="AiSettings.ReasoningEfforts"/>.</summary>
  public string? ReasoningEffort { get; set; }

  /// <summary>Whether thinking is switched on.</summary>
  public bool ReasoningEnabled { get; set; }

  /// <summary>Base URL of the OpenAI compatible embedding API.</summary>
  public string? EmbeddingEndpoint { get; set; }

  /// <summary>The embedding model.</summary>
  public string? EmbeddingModel { get; set; }

  /// <summary>The API key of the embedding API.</summary>
  public string? EmbeddingKey { get; set; }

  /// <summary>Base URL of the OpenAI compatible image API. Null, as sent by older admin apps, keeps the stored one.</summary>
  public string? ImageEndpoint { get; set; }

  /// <summary>The image model. Null keeps the stored one.</summary>
  public string? ImageModel { get; set; }

  /// <summary>The API key of the image API.</summary>
  public string? ImageKey { get; set; }

  /// <summary>Minimum cosine similarity of semantic search hits.</summary>
  [Range(0.05, 0.95)]
  public double SemanticThreshold { get; set; } = AiSettings.DefaultSemanticThreshold;

  /// <summary>
  /// Returns whether the endpoints are http(s) URLs of other servers, the language is a language code and the effort level
  /// is supported.
  /// </summary>
  public bool IsValid() =>
    AiSettings.IsValidEndpoint(SharedEndpoint) && AiSettings.IsValidEndpoint(TranscriptionEndpoint) && AiSettings.IsValidEndpoint(ChatEndpoint)
    && AiSettings.IsValidEndpoint(EmbeddingEndpoint) && AiSettings.IsValidEndpoint(ImageEndpoint) && AiSettings.IsValidLanguage(TranscriptionLanguage)
    && (ReasoningEffort == null || AiSettings.ReasoningEfforts.Contains(ReasoningEffort));
}
