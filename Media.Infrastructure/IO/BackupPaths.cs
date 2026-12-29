using Media.Application.Extensions;
using System;
using System.IO;

namespace Media.Infrastructure.IO;

/// <summary>
/// Restricts paths to the backup folder.
/// </summary>
public static class BackupPaths
{
  /// <summary>
  /// Returns the full path of a file or folder within the backup folder.
  /// </summary>
  /// <param name="root">The backup folder.</param>
  /// <param name="path">The relative path separated by slashes.</param>
  /// <exception cref="UnauthorizedAccessException">If the path leaves the folder or contains a link, which could lead out of it.</exception>
  public static string Resolve(string root, string path)
  {
    if (!path.IsRelativePath())
    {
      throw new UnauthorizedAccessException("The path is not allowed in the backup folder.");
    }

    var current = root;
    foreach (var name in path.Split('/'))
    {
      current = Path.Combine(current, name);
      if (new FileInfo(current).LinkTarget != null)
      {
        throw new UnauthorizedAccessException("Links are not allowed in the backup folder.");
      }
    }

    return current;
  }
}
