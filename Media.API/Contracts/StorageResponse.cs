using System.Collections.Generic;

namespace Media.API.Contracts;

/// <summary>
/// Usage of the storages and the threshold from which admins are warned.
/// </summary>
public class StorageResponse
{
  /// <summary>
  /// Usage of each available storage.
  /// </summary>
  public IList<StorageUsage> Storages { get; set; } = [];

  /// <summary>
  /// Usage in percent from which a storage should be extended.
  /// </summary>
  public int WarningThresholdPercent { get; set; }
}
