using System;

namespace Media.Infrastructure.Exceptions;

/// <summary>
/// Thrown when an AI API rejects a request or returns an unexpected answer.
/// </summary>
/// <param name="message">The reason without credentials.</param>
/// <param name="permanent">Whether a retry cannot succeed without a change of the settings.</param>
/// <param name="statusCode">The HTTP status code of the answer or null if the API did not answer with an error status.</param>
public class AiRequestException(string message, bool permanent = false, int? statusCode = null) : Exception(message)
{
  /// <summary>
  /// The HTTP status code of the answer or null if the API did not answer with an error status.
  /// </summary>
  public int? StatusCode { get; } = statusCode;

  /// <summary>
  /// Whether a retry cannot succeed without a change of the settings.
  /// </summary>
  public bool Permanent { get; } = permanent;
}
