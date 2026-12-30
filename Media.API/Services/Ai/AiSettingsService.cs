using Media.API.Contracts.Ai;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Ai;

/// <summary>
/// Reads, stores and tests the settings of the AI processing. API keys are stored encrypted with ASP.NET Core data protection
/// and never returned.
/// </summary>
public class AiSettingsService(
  ISettingRepository settingRepository,
  IVectorStore vectorStore,
  IDataProtectionProvider provider,
  IAiClient client,
  IAiJobScheduler scheduler,
  IAiJobNotifier notifier) : IAiSettingsService
{
  /// <summary>
  /// Purpose of the data protector. A changed purpose makes stored API keys unreadable.
  /// </summary>
  public const string Purpose = "Ai.ApiKey.v1";

  private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

  // servers often load the image model with the first request
  private static readonly TimeSpan ImageTestTimeout = TimeSpan.FromMinutes(5);

  private static readonly TimeSpan ModelsTimeout = TimeSpan.FromSeconds(15);

  // tasks of models as stated by speaches; most servers, e.g. OpenAI, vLLM, LM Studio or Ollama, state none, so all their models are offered
  private const string TranscriptionTask = "automatic-speech-recognition";
  private const string SpeechTask = "text-to-speech";

  private readonly IDataProtector protector = provider.CreateProtector(Purpose);

  public AiConfiguration Current() => Stored().ApplySharedApi();

  private AiConfiguration Stored()
  {
    var values = settingRepository.GetByPrefix(AiSettings.Prefix);
    return AiSettings.Read(key => values.TryGetValue(key, out var value) ? value : string.Empty, Unprotect);
  }

  public AiStatus Status()
  {
    var configuration = Current();
    return new AiStatus
    {
      Enabled = configuration.Enabled,
      CoverDesign = configuration.Enabled && configuration.Image.IsConfigured,
      VectorStoreAvailable = vectorStore.IsAvailable,
      SemanticSearch = configuration.Enabled && vectorStore.IsAvailable && configuration.Embedding.IsConfigured,
    };
  }

  /// <summary>
  /// Returns the settings without API keys.
  /// </summary>
  public AiSettingsResponse Settings()
  {
    var configuration = Stored();
    return new AiSettingsResponse
    {
      Enabled = configuration.Enabled,
      TitleGeneration = configuration.TitleGeneration,
      ParallelProcessing = configuration.ParallelProcessing,
      StagedProcessing = configuration.StagedProcessing,
      SharedEndpoint = configuration.Shared.Url,
      HasSharedKey = configuration.Shared.Key != null,
      TranscriptionEndpoint = configuration.Transcription.Url,
      TranscriptionModel = configuration.Transcription.Model,
      HasTranscriptionKey = configuration.Transcription.Key != null,
      TranscriptionLanguage = configuration.TranscriptionLanguage,
      ChatEndpoint = configuration.Chat.Url,
      ChatModel = configuration.Chat.Model,
      HasChatKey = configuration.Chat.Key != null,
      ContextTokens = configuration.ContextTokens,
      ReasoningMode = configuration.ReasoningMode,
      ReasoningEffort = configuration.ReasoningEffort,
      ReasoningEfforts = AiSettings.ReasoningEfforts,
      ReasoningEnabled = configuration.ReasoningEnabled,
      EmbeddingEndpoint = configuration.Embedding.Url,
      EmbeddingModel = configuration.Embedding.Model,
      HasEmbeddingKey = configuration.Embedding.Key != null,
      ImageEndpoint = configuration.Image.Url,
      ImageModel = configuration.Image.Model,
      HasImageKey = configuration.Image.Key != null,
      SemanticThreshold = configuration.SemanticThreshold,
      VectorStoreAvailable = vectorStore.IsAvailable,
    };
  }

  /// <summary>
  /// Stores the validated settings and wakes the processing. API keys are kept if null and removed if empty. A changed embedding
  /// API removes all embeddings; transcribed records without embeddings of the configured model are embedded again.
  /// </summary>
  /// <param name="request">The validated settings.</param>
  public async Task Save(AiSettingsRequest request)
  {
    var stored = Stored();
    var before = Current();
    var values = new Dictionary<string, string?>
    {
      [AiSettings.EnabledKey] = request.Enabled.ToString(),
      [AiSettings.TitleGenerationKey] = request.TitleGeneration.ToString(),
      [AiSettings.ParallelProcessingKey] = request.ParallelProcessing.ToString(),
      [AiSettings.StagedProcessingKey] = request.StagedProcessing.ToString(),
      [AiSettings.SharedEndpointKey] = request.SharedEndpoint ?? stored.Shared.Url,
      [AiSettings.TranscriptionEndpointKey] = request.TranscriptionEndpoint,
      [AiSettings.TranscriptionModelKey] = request.TranscriptionModel,
      [AiSettings.TranscriptionLanguageKey] = request.TranscriptionLanguage,
      [AiSettings.ChatEndpointKey] = request.ChatEndpoint,
      [AiSettings.ChatModelKey] = request.ChatModel,
      [AiSettings.ContextTokensKey] = request.ContextTokens.ToString(CultureInfo.InvariantCulture),
      [AiSettings.ReasoningModeKey] = request.ReasoningMode.ToString(),
      [AiSettings.ReasoningEffortKey] = request.ReasoningEffort ?? AiSettings.DefaultReasoningEffort,
      [AiSettings.ReasoningEnabledKey] = request.ReasoningEnabled.ToString(),
      [AiSettings.EmbeddingEndpointKey] = request.EmbeddingEndpoint,
      [AiSettings.EmbeddingModelKey] = request.EmbeddingModel,
      [AiSettings.ImageEndpointKey] = request.ImageEndpoint ?? stored.Image.Url,
      [AiSettings.ImageModelKey] = request.ImageModel ?? stored.Image.Model,
      [AiSettings.SemanticThresholdKey] = request.SemanticThreshold.ToString(CultureInfo.InvariantCulture),
    };
    foreach (var (key, value) in values)
    {
      settingRepository.Save(key, value?.Trim() ?? string.Empty);
    }

    foreach (var (key, apiKey) in new[] { (AiSettings.SharedKeyKey, request.SharedKey), (AiSettings.TranscriptionKeyKey, request.TranscriptionKey), (AiSettings.ChatKeyKey, request.ChatKey), (AiSettings.EmbeddingKeyKey, request.EmbeddingKey), (AiSettings.ImageKeyKey, request.ImageKey) })
    {
      if (apiKey != null)
      {
        SaveKey(key, apiKey.Trim());
      }
    }

    var after = Current();
    if (before.Embedding.Url != after.Embedding.Url || before.Embedding.Model != after.Embedding.Model)
    {
      await vectorStore.Clear().ConfigureAwait(false);
    }

    await scheduler.ScheduleMissingEmbeddings().ConfigureAwait(false);
    notifier.JobsChanged();
  }

  /// <summary>
  /// Sends a small request to the transcription, chat, embedding or image API. The passed settings are used instead of the stored
  /// ones, so they can be tested before saving; a key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The validated settings to test or null to test the stored settings.</param>
  /// <returns>The result or null if the API is unknown.</returns>
  public async Task<AiTestResponse?> Test(string api, AiSettingsRequest? request)
  {
    var configuration = request == null ? Current() : WithRequest(Stored(), request);
    using var timeout = new CancellationTokenSource(api == "image" ? ImageTestTimeout : TestTimeout);
    try
    {
      switch (api)
      {
        case "transcription":
          var path = Path.Combine(Path.GetTempPath(), $"mml-ai-test-{Guid.NewGuid():N}.wav");
          await File.WriteAllBytesAsync(path, SilentWave(), timeout.Token).ConfigureAwait(false);
          try
          {
            await client.Transcribe(configuration.Transcription, configuration.TranscriptionLanguage, path, null, 0, timeout.Token).ConfigureAwait(false);
          }
          finally
          {
            File.Delete(path);
          }

          break;
        case "chat":
          await client.Chat(configuration, "Answer with OK.", "Test", timeout.Token).ConfigureAwait(false);
          break;
        case "embedding":
          await client.Embed(configuration.Embedding, ["Test"], timeout.Token).ConfigureAwait(false);
          break;
        case "image":
          await client.GenerateImage(configuration.Image, "A blue circle", timeout.Token).ConfigureAwait(false);
          break;
        default:
          return null;
      }

      return new AiTestResponse { Success = true };
    }
    catch (Exception e) when (IsRequestError(e))
    {
      return new AiTestResponse { Success = false, Message = ErrorMessage(e), StatusCode = (e as AiRequestException)?.StatusCode };
    }
  }

  /// <summary>
  /// Loads the models of the transcription, chat, embedding or image API with the passed settings. Models, which the API states to be of
  /// another kind, are left out.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The validated settings to use.</param>
  /// <returns>The models or null if the API is unknown.</returns>
  public async Task<AiModelsResponse?> Models(string api, AiSettingsRequest request)
  {
    var configuration = WithRequest(Stored(), request);
    var endpoint = api switch
    {
      "transcription" => configuration.Transcription,
      "chat" => configuration.Chat,
      "embedding" => configuration.Embedding,
      "image" => configuration.Image,
      _ => null,
    };
    if (endpoint == null)
    {
      return null;
    }

    using var timeout = new CancellationTokenSource(ModelsTimeout);
    try
    {
      var models = await client.Models(endpoint, timeout.Token).ConfigureAwait(false);
      var transcribes = api == "transcription";
      var statesTranscription = models.Any(model => model.Task == TranscriptionTask);
      return new AiModelsResponse
      {
        Success = true,
        Models = [.. models
          .Where(model => model.Task != SpeechTask && (transcribes || model.Task != TranscriptionTask))
          .Where(model => !transcribes || model.Task == null || model.Task == TranscriptionTask || !statesTranscription)
          .Select(model => model.Id)
          .Distinct()
          .Order(StringComparer.OrdinalIgnoreCase)],
      };
    }
    catch (Exception e) when (IsRequestError(e))
    {
      return new AiModelsResponse { Success = false, Message = ErrorMessage(e) };
    }
  }

  /// <summary>
  /// Returns whether the exception is an error of an AI API, whose message may be shown.
  /// </summary>
  /// <param name="exception">The exception.</param>
  public static bool IsRequestError(Exception exception) => exception is AiRequestException or HttpRequestException or OperationCanceledException;

  /// <summary>
  /// Returns the message shown for an error of an AI API.
  /// </summary>
  /// <param name="exception">The exception.</param>
  public static string ErrorMessage(Exception exception) => exception is OperationCanceledException ? "Timeout" : exception.Message;

  private void SaveKey(string key, string apiKey) =>
    settingRepository.Save(key, apiKey.Length == 0 ? string.Empty : protector.Protect(apiKey));

  private string? Unprotect(string value)
  {
    try
    {
      return protector.Unprotect(value);
    }
    catch (CryptographicException)
    {
      return null;
    }
  }

  private static AiConfiguration WithRequest(AiConfiguration configuration, AiSettingsRequest request)
  {
    static AiEndpoint Endpoint(AiEndpoint stored, string? url, string? model, string? key) =>
      new(url?.Trim() ?? string.Empty, model?.Trim() ?? string.Empty, key == null ? stored.Key : key.Trim().Length == 0 ? null : key.Trim());

    configuration.Shared = Endpoint(configuration.Shared, request.SharedEndpoint ?? configuration.Shared.Url, null, request.SharedKey);
    configuration.Transcription = Endpoint(configuration.Transcription, request.TranscriptionEndpoint, request.TranscriptionModel, request.TranscriptionKey);
    configuration.TranscriptionLanguage = string.IsNullOrWhiteSpace(request.TranscriptionLanguage) ? null : request.TranscriptionLanguage.Trim();
    configuration.Chat = Endpoint(configuration.Chat, request.ChatEndpoint, request.ChatModel, request.ChatKey);
    configuration.ReasoningMode = request.ReasoningMode;
    configuration.ReasoningEffort = request.ReasoningEffort ?? AiSettings.DefaultReasoningEffort;
    configuration.ReasoningEnabled = request.ReasoningEnabled;
    configuration.Embedding = Endpoint(configuration.Embedding, request.EmbeddingEndpoint, request.EmbeddingModel, request.EmbeddingKey);
    configuration.Image = Endpoint(configuration.Image, request.ImageEndpoint, request.ImageModel, request.ImageKey);
    return configuration.ApplySharedApi();
  }

  // one second of silence as 16 kHz mono wave
  private static byte[] SilentWave()
  {
    const int sampleRate = 16000;
    const int dataLength = sampleRate * 2;
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write("RIFF"u8);
    writer.Write(36 + dataLength);
    writer.Write("WAVEfmt "u8);
    writer.Write(16);
    writer.Write((short)1);
    writer.Write((short)1);
    writer.Write(sampleRate);
    writer.Write(sampleRate * 2);
    writer.Write((short)2);
    writer.Write((short)16);
    writer.Write("data"u8);
    writer.Write(dataLength);
    writer.Write(new byte[dataLength]);
    writer.Flush();
    return stream.ToArray();
  }
}
