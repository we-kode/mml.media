using System;
using System.IO;

namespace Media.Infrastructure.IO;

/// <summary>
/// An own folder for temporary files, which is deleted with everything in it at the end.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
  /// <summary>
  /// Creates the folder.
  /// </summary>
  /// <param name="area">Name of the folder, in which all temporary folders of the same purpose are.</param>
  internal TemporaryFolder(string area)
  {
    Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), area, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path);
  }

  /// <summary>
  /// Path of the folder.
  /// </summary>
  internal string Path { get; }

  public void Dispose() => Directory.Delete(Path, recursive: true);
}
