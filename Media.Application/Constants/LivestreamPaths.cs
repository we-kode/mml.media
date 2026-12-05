namespace Media.Application.Constants;

/// <summary>
/// Paths below the address of the server, at which the reverse proxy forwards livestreams to the media server. {id} is replaced by the id of the livestream.
/// </summary>
public static class LivestreamPaths
{
  /// <summary>
  /// Path for playing a livestream in real time with WHEP.
  /// </summary>
  public const string Whep = "/livestream/webrtc/live/{id}/whep";

  /// <summary>
  /// Path for playing a livestream with LL-HLS, if WebRTC is not possible.
  /// </summary>
  public const string Hls = "/livestream/hls/live/{id}/index.m3u8";
}
