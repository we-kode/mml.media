using System;
using System.Collections.Generic;

namespace Media.Application.Models.Recordings;

/// <summary>
/// The audio of a file.
/// </summary>
/// <param name="Codec">Name of the codec.</param>
/// <param name="Duration">The duration.</param>
/// <param name="BitRateKbs">The bitrate in kbit/s or 0, if it is unknown.</param>
/// <param name="Tags">The tags by their names, which ignore the case.</param>
public record AudioProbe(string Codec, TimeSpan Duration, int BitRateKbs, IReadOnlyDictionary<string, string> Tags)
{
  /// <summary>
  /// Returns the first set tag with one of the names or null.
  /// </summary>
  /// <param name="names">Names of the tag.</param>
  public string? Tag(params string[] names)
  {
    foreach (var name in names)
    {
      if (Tags.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
      {
        return value;
      }
    }

    return null;
  }
}
