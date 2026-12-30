using System;
using System.IO;
using System.Linq;

namespace Media.Application.Constants.Recordings;

/// <summary>
/// Formats of audio files, which can be uploaded.
/// </summary>
public static class AudioFormats
{
  /// <summary>
  /// The file extensions without dot. All files except MP3 files are converted to MP3.
  /// </summary>
  public static readonly string[] Extensions = ["mp3", "m4a", "m4b", "mp4", "flac", "ogg", "opus", "wav", "aif", "aiff"];

  /// <summary>
  /// Returns whether files with the extension of the name can be uploaded.
  /// </summary>
  /// <param name="fileName">The file name.</param>
  public static bool IsSupported(string fileName) => Extensions.Contains(Path.GetExtension(fileName).TrimStart('.'), StringComparer.OrdinalIgnoreCase);
}
