using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System;

namespace Media.Infrastructure.Services.Ai;

public class TranscriptService(ITranscriptRepository transcriptRepository, IAiRepository aiRepository) : ITranscriptService
{
  public void Save(Guid recordId, string rawText, string? preparedText)
  {
    transcriptRepository.Save(new Transcript
    {
      RecordId = recordId,
      RawText = rawText,
      PreparedText = preparedText,
      Prompt = transcriptRepository.Get(recordId)?.Prompt,
    }, edited: true);
    aiRepository.Enqueue([recordId], AiJobStep.Embed, force: false);
  }
}
