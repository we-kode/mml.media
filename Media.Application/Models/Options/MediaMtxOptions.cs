namespace Media.Application.Models.Options;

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
  /// Host name of MediaMTX in the internal network. Only requests from its addresses reach the authentication of MediaMTX.
  /// </summary>
  public string Host { get; set; } = "wekode.mml.mediamtx";

  /// <summary>
  /// Internal http port, on which MediaMTX asks Media to authenticate readers and publishers. The reverse proxy never forwards to it.
  /// </summary>
  public int HookPort { get; set; } = 5053;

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
}
