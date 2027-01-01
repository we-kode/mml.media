namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Request of MediaMTX to authenticate a reader, a publisher or an api call.
/// </summary>
public class MediaMtxAuthRequest
{
  /// <summary>
  /// User name sent by the client.
  /// </summary>
  public string? User { get; set; }

  /// <summary>
  /// Password sent by the client.
  /// </summary>
  public string? Password { get; set; }

  /// <summary>
  /// Bearer token sent by the client.
  /// </summary>
  public string? Token { get; set; }

  /// <summary>
  /// Address of the client.
  /// </summary>
  public string? Ip { get; set; }

  /// <summary>
  /// Requested action: publish, read, playback, api, metrics or pprof.
  /// </summary>
  public string? Action { get; set; }

  /// <summary>
  /// Requested path, e.g. live/{id}.
  /// </summary>
  public string? Path { get; set; }

  /// <summary>
  /// Protocol of the client: rtsp, rtmp, hls, webrtc, srt or moq.
  /// </summary>
  public string? Protocol { get; set; }

  /// <summary>
  /// Id of the session.
  /// </summary>
  public string? Id { get; set; }
}
