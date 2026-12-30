using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Sends the requests of the processing of jobs, as soon as no admin waits for an answer of the AI.
/// </summary>
/// <param name="client">The client, which sends the requests.</param>
/// <param name="priority">Knows whether an admin waits.</param>
public class BackgroundAiClient(IAiClient client, AiPriority priority) : IAiClient
{
  public async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, double temperature, CancellationToken cancellationToken)
  {
    await priority.WhenIdle(cancellationToken).ConfigureAwait(false);
    return await client.Transcribe(endpoint, language, filePath, prompt, temperature, cancellationToken).ConfigureAwait(false);
  }

  public async Task<(string Content, bool Truncated)> Chat(AiConfiguration configuration, string system, string user, CancellationToken cancellationToken)
  {
    await priority.WhenIdle(cancellationToken).ConfigureAwait(false);
    return await client.Chat(configuration, system, user, cancellationToken).ConfigureAwait(false);
  }

  public async Task<byte[]> GenerateImage(AiEndpoint endpoint, string prompt, CancellationToken cancellationToken)
  {
    await priority.WhenIdle(cancellationToken).ConfigureAwait(false);
    return await client.GenerateImage(endpoint, prompt, cancellationToken).ConfigureAwait(false);
  }

  public async Task<IList<AiModel>> Models(AiEndpoint endpoint, CancellationToken cancellationToken)
  {
    await priority.WhenIdle(cancellationToken).ConfigureAwait(false);
    return await client.Models(endpoint, cancellationToken).ConfigureAwait(false);
  }

  public async Task<IList<float[]>> Embed(AiEndpoint endpoint, IList<string> texts, CancellationToken cancellationToken)
  {
    await priority.WhenIdle(cancellationToken).ConfigureAwait(false);
    return await client.Embed(endpoint, texts, cancellationToken).ConfigureAwait(false);
  }
}
