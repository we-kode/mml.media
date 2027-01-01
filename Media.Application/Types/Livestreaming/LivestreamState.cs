namespace Media.Application.Types.Livestreaming;

/// <summary>
/// Current state of a livestream.
/// </summary>
public enum LivestreamState
{
  /// <summary>
  /// Stopped by an admin.
  /// </summary>
  Stopped = 0,

  /// <summary>
  /// Started, but the source sends nothing for a while.
  /// </summary>
  Offline = 1,

  /// <summary>
  /// The source sends and clients can listen.
  /// </summary>
  Online = 2,

  /// <summary>
  /// The source is only connected while somebody listens. Clients can listen.
  /// </summary>
  Standby = 3,

  /// <summary>
  /// The source can not be used, e.g. because its credentials can not be decrypted or its address is not allowed.
  /// </summary>
  Error = 4,

  /// <summary>
  /// Started recently and the source did not send yet.
  /// </summary>
  Connecting = 5,

  /// <summary>
  /// The source sent and stopped a short time ago, it often comes back.
  /// </summary>
  SourceLost = 6,
}
