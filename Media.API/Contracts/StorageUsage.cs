using System;

namespace Media.API.Contracts;

/// <summary>
/// Usage of the filesystem a configured storage path lies on.
/// </summary>
public class StorageUsage
{
  /// <summary>
  /// Name of the storage, e.g. Records or Data.
  /// </summary>
  public string Name { get; set; } = string.Empty;

  /// <summary>
  /// Size of the filesystem in bytes.
  /// </summary>
  public long TotalBytes { get; set; }

  /// <summary>
  /// Free bytes available on the filesystem.
  /// </summary>
  public long FreeBytes { get; set; }

  /// <summary>
  /// Used bytes of the filesystem.
  /// </summary>
  public long UsedBytes => TotalBytes - FreeBytes;

  /// <summary>
  /// Used share of the filesystem in percent.
  /// </summary>
  public double UsedPercent => TotalBytes == 0 ? 0 : Math.Round(UsedBytes * 100d / TotalBytes, 1);
}
