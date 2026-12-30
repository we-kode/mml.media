using System;

namespace Media.Application.Constants.Livestreaming;

/// <summary>
/// Paths of livestreams: in MediaMTX and below the address of the server, at which the reverse proxy forwards them to MediaMTX.
/// </summary>
public static class LivestreamPaths
{
  /// <summary>
  /// Prefix of the paths of livestreams in MediaMTX, from which clients listen.
  /// </summary>
  public const string LivePrefix = "live/";

  /// <summary>
  /// Prefix of the paths in MediaMTX, to which encoders send with RTMP or SRT. Media transcodes them into the path of the livestream.
  /// </summary>
  public const string IngestPrefix = "ingest/";

  /// <summary>
  /// Returns the path of a livestream in MediaMTX.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The name of the path.</returns>
  public static string Live(Guid id) => $"{LivePrefix}{id}";

  /// <summary>
  /// Returns the path in MediaMTX, to which encoders of a livestream send with RTMP or SRT.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The name of the path.</returns>
  public static string Ingest(Guid id) => $"{IngestPrefix}{id}";

  /// <summary>
  /// Path for playing a livestream in real time with WHEP. {id} is replaced by the id of the livestream.
  /// </summary>
  public const string Whep = "/livestream/webrtc/live/{id}/whep";

  /// <summary>
  /// Path for playing a livestream with LL-HLS, if WebRTC is not possible. {id} is replaced by the id of the livestream.
  /// </summary>
  public const string Hls = "/livestream/hls/live/{id}/index.m3u8";

  /// <summary>
  /// Path, to which OBS, browsers and encoders send with WHIP. {id} is replaced by the id of the livestream.
  /// </summary>
  public const string Whip = "/livestream/webrtc/live/{id}/whip";

  /// <summary>
  /// Path, to which broadcast software sends like to an Icecast server. {id} is replaced by the id of the livestream.
  /// </summary>
  public const string Icecast = "/livestream/ingest/{id}";
}
