using Media.Application.Types.Ai;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Media.Application.Models.Ai;

/// <summary>
/// Keys, defaults and validation of the settings of the AI processing.
/// </summary>
public static class AiSettings
{
  /// <summary>
  /// Prefix of all AI setting keys. These keys are only changed through the AI settings endpoint.
  /// </summary>
  public const string Prefix = "Ai";

  /// <summary>Key of the setting which enables the AI processing.</summary>
  public const string EnabledKey = "AiEnabled";

  /// <summary>Key of the setting which enables the title generation.</summary>
  public const string TitleGenerationKey = "AiTitleGeneration";

  /// <summary>Key of the setting whether one record is transcribed while another one is prepared.</summary>
  public const string ParallelProcessingKey = "AiParallelProcessing";

  /// <summary>Key of the setting whether all due records are processed step by step.</summary>
  public const string StagedProcessingKey = "AiStagedProcessing";

  /// <summary>Key of the base URL of the shared API.</summary>
  public const string SharedEndpointKey = "AiSharedEndpoint";

  /// <summary>Key of the protected API key of the shared API.</summary>
  public const string SharedKeyKey = "AiSharedKey";

  /// <summary>Key of the base URL of the transcription API.</summary>
  public const string TranscriptionEndpointKey = "AiTranscriptionEndpoint";

  /// <summary>Key of the transcription model.</summary>
  public const string TranscriptionModelKey = "AiTranscriptionModel";

  /// <summary>Key of the protected API key of the transcription API.</summary>
  public const string TranscriptionKeyKey = "AiTranscriptionKey";

  /// <summary>Key of the optional language hint of the transcription.</summary>
  public const string TranscriptionLanguageKey = "AiTranscriptionLanguage";

  /// <summary>Key of the base URL of the chat API.</summary>
  public const string ChatEndpointKey = "AiChatEndpoint";

  /// <summary>Key of the chat model.</summary>
  public const string ChatModelKey = "AiChatModel";

  /// <summary>Key of the protected API key of the chat API.</summary>
  public const string ChatKeyKey = "AiChatKey";

  /// <summary>Key of the context window of the chat model in tokens.</summary>
  public const string ContextTokensKey = "AiContextTokens";

  /// <summary>Key of the reasoning mode of the chat model.</summary>
  public const string ReasoningModeKey = "AiReasoningMode";

  /// <summary>Key of the reasoning effort level.</summary>
  public const string ReasoningEffortKey = "AiReasoningEffort";

  /// <summary>Key of the thinking switch.</summary>
  public const string ReasoningEnabledKey = "AiReasoningEnabled";

  /// <summary>Key of the base URL of the embedding API.</summary>
  public const string EmbeddingEndpointKey = "AiEmbeddingEndpoint";

  /// <summary>Key of the embedding model.</summary>
  public const string EmbeddingModelKey = "AiEmbeddingModel";

  /// <summary>Key of the protected API key of the embedding API.</summary>
  public const string EmbeddingKeyKey = "AiEmbeddingKey";

  /// <summary>Key of the base URL of the image API.</summary>
  public const string ImageEndpointKey = "AiImageEndpoint";

  /// <summary>Key of the image model.</summary>
  public const string ImageModelKey = "AiImageModel";

  /// <summary>Key of the protected API key of the image API.</summary>
  public const string ImageKeyKey = "AiImageKey";

  /// <summary>Key of the minimum similarity of semantic search hits.</summary>
  public const string SemanticThresholdKey = "AiSemanticThreshold";

  /// <summary>Context window used if none is stored.</summary>
  public const int DefaultContextTokens = 8192;

  /// <summary>Smallest accepted context window.</summary>
  public const int MinContextTokens = 2048;

  /// <summary>Largest accepted context window.</summary>
  public const int MaxContextTokens = 2_000_000;

  /// <summary>Minimum similarity used if none is stored.</summary>
  public const double DefaultSemanticThreshold = 0.5;

  /// <summary>Minimum cosine similarity of the transcripts of similar records.</summary>
  public const double SimilarRecordsThreshold = 0.85;

  /// <summary>Reasoning effort level used if none is stored.</summary>
  public const string DefaultReasoningEffort = "medium";

  /// <summary>What titles are created from, if the genre is not transcribed.</summary>
  public const AiTitleMode DefaultTitleMode = AiTitleMode.Beginning;

  /// <summary>
  /// The reasoning effort levels of the OpenAI chat API. Not every model supports every level.
  /// </summary>
  public static readonly IReadOnlyList<string> ReasoningEfforts = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];

  /// <summary>
  /// Returns whether the key belongs to the AI settings.
  /// </summary>
  /// <param name="key">Key of a setting.</param>
  public static bool IsAiKey(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

  /// <summary>
  /// Prefix of the host names of the services of the deployment, which AI endpoints must not point to.
  /// </summary>
  public const string ServiceHostPrefix = "wekode.mml.";

  /// <summary>
  /// Returns whether the value is an absolute http or https URL without credentials, query or fragment.
  /// Media itself (localhost, loopback addresses) and the other services of the deployment are not allowed; servers in the network are.
  /// </summary>
  /// <param name="value">The value to check.</param>
  public static bool IsValidEndpoint(string? value) =>
    string.IsNullOrEmpty(value)
    || (Uri.TryCreate(value, UriKind.Absolute, out var uri)
      && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
      && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)
      && !uri.IsLoopback && uri.Host != "0.0.0.0" && uri.Host != "[::]"
      && !uri.Host.StartsWith(ServiceHostPrefix, StringComparison.OrdinalIgnoreCase));

  /// <summary>
  /// Returns whether the value is empty or a two or three letter language code.
  /// </summary>
  /// <param name="value">The value to check.</param>
  public static bool IsValidLanguage(string? value) =>
    string.IsNullOrEmpty(value) || (value.Length is 2 or 3 && value.All(char.IsAsciiLetterLower));

  /// <summary>
  /// Returns the base URL of an API without trailing slash and without a trailing "/v1", which is added to every request.
  /// </summary>
  /// <param name="endpoint">The stored endpoint.</param>
  public static string BaseUrl(string endpoint)
  {
    var url = endpoint.Trim().TrimEnd('/');
    return url.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? url[..^3] : url;
  }

  /// <summary>
  /// Reads the stored settings.
  /// </summary>
  /// <param name="get">Returns the stored value of a key or an empty string.</param>
  /// <param name="unprotect">Decrypts a stored API key, returns null if it cannot be decrypted.</param>
  public static AiConfiguration Read(Func<string, string> get, Func<string, string?> unprotect)
  {
    string? Secret(string key) => get(key) is { Length: > 0 } value ? unprotect(value) : null;

    return new AiConfiguration
    {
      Enabled = bool.TryParse(get(EnabledKey), out var enabled) && enabled,
      TitleGeneration = bool.TryParse(get(TitleGenerationKey), out var title) && title,
      ParallelProcessing = bool.TryParse(get(ParallelProcessingKey), out var parallel) && parallel,
      StagedProcessing = bool.TryParse(get(StagedProcessingKey), out var staged) && staged,
      Shared = new AiEndpoint(get(SharedEndpointKey), string.Empty, Secret(SharedKeyKey)),
      Transcription = new AiEndpoint(get(TranscriptionEndpointKey), get(TranscriptionModelKey), Secret(TranscriptionKeyKey)),
      TranscriptionLanguage = get(TranscriptionLanguageKey) is { Length: > 0 } language ? language : null,
      Chat = new AiEndpoint(get(ChatEndpointKey), get(ChatModelKey), Secret(ChatKeyKey)),
      ContextTokens = int.TryParse(get(ContextTokensKey), out var tokens) && tokens is >= MinContextTokens and <= MaxContextTokens ? tokens : DefaultContextTokens,
      ReasoningMode = Enum.TryParse<AiReasoningMode>(get(ReasoningModeKey), out var mode) && Enum.IsDefined(mode) ? mode : AiReasoningMode.Default,
      ReasoningEffort = ReasoningEfforts.Contains(get(ReasoningEffortKey)) ? get(ReasoningEffortKey) : DefaultReasoningEffort,
      ReasoningEnabled = bool.TryParse(get(ReasoningEnabledKey), out var thinking) && thinking,
      Embedding = new AiEndpoint(get(EmbeddingEndpointKey), get(EmbeddingModelKey), Secret(EmbeddingKeyKey)),
      Image = new AiEndpoint(get(ImageEndpointKey), get(ImageModelKey), Secret(ImageKeyKey)),
      SemanticThreshold = double.TryParse(get(SemanticThresholdKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) && threshold is > 0 and < 1
        ? threshold : DefaultSemanticThreshold,
    };
  }
}
