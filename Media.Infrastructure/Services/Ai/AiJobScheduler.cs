using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

public class AiJobScheduler(
  ISettingRepository settingRepository,
  IAiRepository aiRepository,
  ITranscriptRepository transcriptRepository,
  IVectorStore vectorStore) : IAiJobScheduler
{
  public void Schedule(Guid recordId)
  {
    if (!bool.TryParse(settingRepository.Get(AiSettings.EnabledKey, string.Empty), out var enabled) || !enabled
      || aiRepository.Plan(recordId) is not { Transcribe: true }
      || transcriptRepository.Get(recordId) != null)
    {
      return;
    }

    aiRepository.Enqueue([recordId], AiJobStep.Transcribe, force: false);
  }

  public async Task<int> ScheduleMissingEmbeddings()
  {
    var embedding = new AiConfiguration
    {
      Shared = new AiEndpoint(settingRepository.Get(AiSettings.SharedEndpointKey, string.Empty), string.Empty, null),
      Embedding = new AiEndpoint(settingRepository.Get(AiSettings.EmbeddingEndpointKey, string.Empty), settingRepository.Get(AiSettings.EmbeddingModelKey, string.Empty), null),
    }.ApplySharedApi().Embedding;
    if (!vectorStore.IsAvailable || !embedding.IsConfigured)
    {
      return 0;
    }

    var missing = await vectorStore.Missing(embedding.Model).ConfigureAwait(false);
    aiRepository.Enqueue(missing, AiJobStep.Embed, force: false);
    return missing.Count;
  }
}
