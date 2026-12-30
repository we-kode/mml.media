using Media.Application.Models;

namespace Media.Application.Constants.Recordings;

/// <summary>
/// Defines the compression of uploaded records.
/// </summary>
public static class Compression
{
  /// <summary>
  /// Key of the setting with the bitrate of all genres without an own one.
  /// </summary>
  public const string SettingKey = nameof(Settings.CompressionRate);

  /// <summary>
  /// The bitrate in kbit/s, if none is set.
  /// </summary>
  public const int DefaultBitrate = 192;
}
