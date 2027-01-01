using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Media.Infrastructure.IO;

/// <summary>
/// Reads which drive is mounted to a folder of the container.
/// </summary>
public static partial class MountInfo
{
  private const int RootField = 3;
  private const int MountPointField = 4;

  /// <summary>
  /// Returns the kind of the drive mounted to the path, e.g. cifs, or null, if nothing is mounted there. It stays the same, if a network
  /// drive moves to another address, and changes, if the drive is not mounted on the host, so its folder belongs to the disk of the host.
  /// </summary>
  /// <param name="lines">Lines of the file mountinfo of a process.</param>
  /// <param name="path">The path.</param>
  public static string? Identify(IEnumerable<string> lines, string path)
  {
    // later mounts cover earlier ones at the same path
    var line = lines.LastOrDefault(line => line.Split(' ') is { Length: > MountPointField } fields && Unescape(fields[MountPointField]) == path);
    if (line?.Split(" - ") is not [var mount, var drive, ..] || drive.Split(' ') is not [var fileSystem, var source, ..])
    {
      return null;
    }

    // a second disk often has the same file system as the host, but unlike a folder of the host it is mounted completely
    return source.StartsWith("/dev/", StringComparison.Ordinal) && mount.Split(' ')[RootField] == "/" ? $"{fileSystem} disk" : fileSystem;
  }

  private static string Unescape(string value) => Escaped().Replace(value, match => ((char)Convert.ToInt32(match.Groups[1].Value, 8)).ToString());

  [GeneratedRegex(@"\\([0-7]{3})")]
  private static partial Regex Escaped();
}
