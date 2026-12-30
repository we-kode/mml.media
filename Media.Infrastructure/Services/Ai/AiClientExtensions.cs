using Media.Application.Contracts.Services.Ai;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Requests shared by the processing of jobs and the suggestions.
/// </summary>
public static class AiClientExtensions
{
  /// <summary>
  /// Sends one chat request and fails, if the answer was cut off.
  /// </summary>
  /// <param name="client">The client.</param>
  /// <param name="configuration">The chat API and reasoning settings.</param>
  /// <param name="system">The system prompt.</param>
  /// <param name="user">The user message.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public static async Task<string> Complete(this IAiClient client, AiConfiguration configuration, string system, string user, CancellationToken cancellationToken)
  {
    var (content, truncated) = await client.Chat(configuration, system, user, cancellationToken).ConfigureAwait(false);
    return truncated
      ? throw new AiRequestException("The answer of the chat model was cut off. Increase the context window of the model.", permanent: true)
      : content;
  }

  /// <summary>
  /// Returns a title, which names the topic of the text, or null if the model gives none.
  /// </summary>
  /// <param name="client">The client.</param>
  /// <param name="configuration">The chat API and reasoning settings.</param>
  /// <param name="text">The text or its outline.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public static async Task<string?> GenerateTitle(this IAiClient client, AiConfiguration configuration, string text, CancellationToken cancellationToken)
  {
    var answer = await client.Complete(configuration, AiPrompts.Title, text, cancellationToken).ConfigureAwait(false);
    if (answer.WithoutThinking().Split('\n').FirstOrDefault()?.WordCount() > TranscriptTextExtensions.MaxTitleWords)
    {
      answer = await client.Complete(configuration, AiPrompts.Title + "\nYour last title was too long. Use at most seven words.", text, cancellationToken).ConfigureAwait(false);
    }

    return answer.ToTitle();
  }
}
