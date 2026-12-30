namespace Media.Application.Types.Livestreaming;

/// <summary>
/// Whether a livestream sends audio only or video with audio.
/// </summary>
public enum LivestreamKind
{
  /// <summary>
  /// Audio only.
  /// </summary>
  Audio = 0,

  /// <summary>
  /// Video with audio.
  /// </summary>
  Video = 1,
}
