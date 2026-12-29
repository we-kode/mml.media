using System.IO;

namespace Media.Infrastructure.IO;

/// <summary>
/// Recognizes the reasons of failed file operations.
/// </summary>
public static class IOExceptionExtensions
{
  private const int WindowsDiskFull = unchecked((int)0x80070070);
  private const int LinuxDiskFull = 28;
  private const int LinuxQuotaExceeded = 122;

  /// <summary>
  /// Returns whether the operation failed, because no space is left.
  /// </summary>
  /// <param name="exception">The exception.</param>
  public static bool IsDiskFull(this IOException exception) => exception.HResult is WindowsDiskFull or LinuxDiskFull or LinuxQuotaExceeded;
}
