namespace Media.Application.Models.Livestreaming;

/// <summary>
/// A session reading a path of MediaMTX.
/// </summary>
/// <param name="Type">Type of the session, e.g. <see cref="WebRtc"/>.</param>
/// <param name="Id">Id of the session, which is also sent in the authentication request of the session.</param>
public record MediaMtxReader(string Type, string Id)
{
  /// <summary>
  /// Type of a session playing with WebRTC.
  /// </summary>
  public const string WebRtc = "webRTCSession";

  /// <summary>
  /// Type of a session playing with HLS.
  /// </summary>
  public const string Hls = "hlsSession";

  /// <summary>
  /// Whether the session is a listener, who plays with WebRTC or HLS.
  /// </summary>
  public bool IsListener => Type is WebRtc or Hls;
}
