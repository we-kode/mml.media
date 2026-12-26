using Media.Application.Models.Ai;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services;

/// <summary>
/// Calls OpenAI compatible APIs.
/// </summary>
public interface IAiClient
{
  /// <summary>
  /// Transcribes an audio file of at most 25 MB with the times of its parts, if the API returns them.
  /// </summary>
  /// <param name="endpoint">The transcription API.</param>
  /// <param name="language">The optional language hint.</param>
  /// <param name="filePath">Path of the audio file.</param>
  /// <param name="prompt">The end of the transcript of the previous segment or null.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The transcript with the times of its parts.</returns>
  Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, CancellationToken cancellationToken);

  /// <summary>
  /// Sends one chat request without output limit.
  /// </summary>
  /// <param name="configuration">The chat API and reasoning settings.</param>
  /// <param name="system">The system prompt.</param>
  /// <param name="user">The user message.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The answer without reasoning and whether it was cut off, because the context was exhausted.</returns>
  Task<(string Content, bool Truncated)> Chat(AiConfiguration configuration, string system, string user, CancellationToken cancellationToken);

  /// <summary>
  /// Returns the embeddings of the texts in their order.
  /// </summary>
  /// <param name="endpoint">The embedding API.</param>
  /// <param name="texts">The texts.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  Task<IList<float[]>> Embed(AiEndpoint endpoint, IList<string> texts, CancellationToken cancellationToken);
}
