using Media.API.Contracts.Ai;
using Media.API.Services.Livestreaming;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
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
  IAiJobScheduler scheduler,
  IAiJobNotifier notifier) : IAiSettingsService
{
  /// <summary>
  /// Purpose of the data protector. A changed purpose makes stored API keys unreadable.
  /// </summary>
  public const string Purpose = "Ai.ApiKey.v1";

  private readonly IDataProtector protector = provider.CreateProtector(Purpose);

  public AiConfiguration Current() => Stored().ApplySharedApi();

  /// <summary>
  /// Returns the configuration with unsaved settings. An API key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="request">The validated settings or null for the stored settings.</param>
  public AiConfiguration With(AiSettingsRequest? request) => request == null ? Current() : WithRequest(Stored(), request);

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

    foreach (var (key, apiKey, endpoint, url) in new[]
    {
      (AiSettings.SharedKeyKey, request.SharedKey, stored.Shared, request.SharedEndpoint ?? stored.Shared.Url),
      (AiSettings.TranscriptionKeyKey, request.TranscriptionKey, stored.Transcription, request.TranscriptionEndpoint),
      (AiSettings.ChatKeyKey, request.ChatKey, stored.Chat, request.ChatEndpoint),
      (AiSettings.EmbeddingKeyKey, request.EmbeddingKey, stored.Embedding, request.EmbeddingEndpoint),
      (AiSettings.ImageKeyKey, request.ImageKey, stored.Image, request.ImageEndpoint ?? stored.Image.Url),
    })
    {
      if (apiKey != null)
      {
        SaveKey(key, apiKey.Trim());
      }
      else if (!KeepsKey(endpoint, url))
      {
        SaveKey(key, string.Empty);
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

  // A stored key is only sent to the server it was entered for, so nobody can read it by changing the url.
  private static bool KeepsKey(AiEndpoint stored, string? url) =>
    string.IsNullOrWhiteSpace(url) || LivestreamSourceChanges.SameHost(stored.Url, url.Trim());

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
      new(url?.Trim() ?? string.Empty, model?.Trim() ?? string.Empty, key == null ? KeepsKey(stored, url) ? stored.Key : null : key.Trim().Length == 0 ? null : key.Trim());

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
}
