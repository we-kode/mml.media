namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Options of the media server MediaMTX, which are configured in the section <c>MediaMtx</c> of the appsettings.
/// </summary>
public class MediaMtxOptions
{
  /// <summary>
  /// Name of the section in the appsettings.
  /// </summary>
  public const string Section = "MediaMtx";

  /// <summary>
  /// Internal address of the control api of MediaMTX.
  /// </summary>
  public string ApiUrl { get; set; } = "http://wekode.mml.mediamtx:9997";

  /// <summary>
  /// Internal RTSP address of MediaMTX, to which the publishers of Media send.
  /// </summary>
  public string RtspUrl { get; set; } = "rtsp://wekode.mml.mediamtx:8554";

  /// <summary>
  /// Host name of MediaMTX in the internal network. Only requests from its addresses reach the authentication of MediaMTX.
  /// </summary>
  public string Host { get; set; } = "wekode.mml.mediamtx";

  /// <summary>
  /// Internal http port, on which MediaMTX asks Media to authenticate readers and publishers. The reverse proxy never forwards to it.
  /// </summary>
  public int HookPort { get; set; } = 5053;

  /// <summary>
  /// Port on the loopback address, on which ffmpeg reads HLS sources through Media.
  /// </summary>
  public int HlsProxyPort { get; set; } = 5054;

  /// <summary>
  /// Seconds between two status queries of the livestreams.
  /// </summary>
  public int StatusIntervalSeconds { get; set; } = 1;

  /// <summary>
  /// Seconds between two comparisons of the livestreams in the database with the paths of MediaMTX.
  /// </summary>
  public int ReconcileIntervalSeconds { get; set; } = 30;

  /// <summary>
  /// Hours after which a listening session ends at the latest.
  /// </summary>
  public int MaxSessionHours { get; set; } = 24;

  /// <summary>
  /// Livestreams a client may play at the same time. Further sessions are rejected, admins have no limit.
  /// </summary>
  public int MaxSessionsPerClient { get; set; } = 2;
}
