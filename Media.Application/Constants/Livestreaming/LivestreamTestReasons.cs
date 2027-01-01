namespace Media.Application.Constants.Livestreaming;

/// <summary>
/// Reasons, why the test of a livestream source failed, which the admin app shows with a hint how to fix them.
/// </summary>
public static class LivestreamTestReasons
{
  /// <summary>
  /// The name of the host can not be resolved.
  /// </summary>
  public const string HostNotFound = "HOST_NOT_FOUND";

  /// <summary>
  /// The host refuses connections on the port.
  /// </summary>
  public const string ConnectionRefused = "CONNECTION_REFUSED";

  /// <summary>
  /// The host can not be reached over the network.
  /// </summary>
  public const string HostUnreachable = "HOST_UNREACHABLE";

  /// <summary>
  /// The source did not answer in time.
  /// </summary>
  public const string Timeout = "TIMEOUT";

  /// <summary>
  /// The encrypted connection failed, e.g. because of an invalid certificate.
  /// </summary>
  public const string TlsFailed = "TLS_FAILED";

  /// <summary>
  /// The source answered with an http error, whose status is sent along.
  /// </summary>
  public const string HttpError = "HTTP_ERROR";

  /// <summary>
  /// The source redirected too often.
  /// </summary>
  public const string TooManyRedirects = "TOO_MANY_REDIRECTS";

  /// <summary>
  /// The source resolves or redirects to an address, which may not be connected, e.g. an internal one.
  /// </summary>
  public const string ForbiddenTarget = "FORBIDDEN_TARGET";

  /// <summary>
  /// The source sends no audio or video, whose content type is sent along.
  /// </summary>
  public const string UnsupportedFormat = "UNSUPPORTED_FORMAT";

  /// <summary>
  /// The source sends no HLS playlist, whose content type is sent along.
  /// </summary>
  public const string NotAPlaylist = "NOT_A_PLAYLIST";

  /// <summary>
  /// The source answered without content.
  /// </summary>
  public const string EmptyResponse = "EMPTY_RESPONSE";

  /// <summary>
  /// The channel of the channel server exists, but does not send at the moment. The source works nevertheless.
  /// </summary>
  public const string ChannelNotLive = "CHANNEL_NOT_LIVE";
}
