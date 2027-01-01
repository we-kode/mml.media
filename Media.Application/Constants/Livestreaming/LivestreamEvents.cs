namespace Media.Application.Constants.Livestreaming;

/// <summary>
/// Events of the livestream hub, which admins and clients receive.
/// </summary>
public static class LivestreamEvents
{
  /// <summary>
  /// Sent when the state of a livestream changed, with its id and state.
  /// </summary>
  public const string StatusChanged = "LIVESTREAM_STATUS";

  /// <summary>
  /// Sent to admins when the number of listening clients of a livestream changed.
  /// </summary>
  public const string ListenersChanged = "LIVESTREAM_LISTENERS";

  /// <summary>
  /// Sent to admins when the source connected by Media restarted or failed.
  /// </summary>
  public const string DiagnosticsChanged = "LIVESTREAM_DIAGNOSTICS";

  /// <summary>
  /// Sent 20 times per second with the loudness of a livestream to the connections, which subscribed it.
  /// </summary>
  public const string Levels = "LIVESTREAM_LEVELS";

  /// <summary>
  /// Livestreams one connection may receive <see cref="Levels"/> of at the same time. Every livestream with subscribers runs a reader of its
  /// loudness, so a single connection can not start readers for any number of livestreams.
  /// </summary>
  public const int MaxLevelSubscriptions = 100;
}
