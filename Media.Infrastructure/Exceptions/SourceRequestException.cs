using System.Net.Http;

namespace Media.Infrastructure.Exceptions;

/// <summary>
/// A request to a livestream source failed for a known reason.
/// </summary>
/// <param name="reason">The reason of <see cref="Application.Constants.Livestreaming.LivestreamTestReasons"/>.</param>
/// <param name="message">The message of the exception.</param>
public class SourceRequestException(string reason, string message) : HttpRequestException(message)
{
  /// <summary>
  /// The reason of <see cref="Application.Constants.Livestreaming.LivestreamTestReasons"/>.
  /// </summary>
  public string Reason { get; } = reason;
}
