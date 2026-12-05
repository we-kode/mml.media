namespace Media.Application.Types;

/// <summary>
/// Where the audio or video of a livestream comes from.
/// </summary>
public enum LivestreamSourceType
{
  /// <summary>
  /// Internet radio, Icecast, http stream or HLS, which is pulled from an url.
  /// </summary>
  HttpPull = 0,

  /// <summary>
  /// Sound card or mixing desk connected to the server.
  /// </summary>
  LocalInput = 1,

  /// <summary>
  /// Virtual sound card of the server, e.g. a PulseAudio or PipeWire source.
  /// </summary>
  VirtualInput = 2,

  /// <summary>
  /// Channel of an ecg stream instance, which is pulled with WHEP.
  /// </summary>
  EcgStream = 3,

  /// <summary>
  /// WebRTC source, which is pulled with WHEP.
  /// </summary>
  WebRtcPull = 4,

  /// <summary>
  /// OBS, browser or encoder, which sends with WHIP.
  /// </summary>
  WebRtcPush = 5,

  /// <summary>
  /// Camera or encoder, which is pulled with RTSP or SRT.
  /// </summary>
  RtspSrtPull = 6,

  /// <summary>
  /// Encoder, which sends with RTMP, SRT or RTSP.
  /// </summary>
  RtspSrtRtmpPush = 7,

  /// <summary>
  /// Broadcast software, which sends like to an Icecast server, e.g. BUTT.
  /// </summary>
  IcecastPush = 8,
}
