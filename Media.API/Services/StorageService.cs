using Media.API.Contracts;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Types.Backup;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Services;

/// <summary>
/// Reads the usage of the storages of the server.
/// </summary>
public class StorageService(ISettingRepository settingRepository, IBackupService backupService, IConfiguration configuration)
{
  private static readonly Dictionary<string, string> defaultPaths = new() { { "Records", "/records" }, { "Data", "/" } };

  /// <summary>
  /// Returns the usage of the configured storages, which are available, and of the connected backup folder with the threshold from which admins are warned.
  /// </summary>
  public async Task<StorageResponse> Usage()
  {
    var paths = configuration.GetSection("Storage:Paths").Get<Dictionary<string, string>>();
    var storages = (paths is { Count: > 0 } ? paths : defaultPaths)
      .Select(path => ReadUsage(path.Key, path.Value))
      .OfType<StorageUsage>()
      .ToList();
    if (await backupService.Status().ConfigureAwait(false) is { State: BackupTargetState.Connected, TotalBytes: { } total, FreeBytes: { } free })
    {
      storages.Add(new StorageUsage { Name = "Backup", TotalBytes = total, FreeBytes = free });
    }

    return new StorageResponse
    {
      Storages = storages,
      WarningThresholdPercent = StorageWarning.Percent(settingRepository.Get(StorageWarning.SettingKey, string.Empty))
    };
  }

  private static StorageUsage? ReadUsage(string name, string path)
  {
    try
    {
      if (!Directory.Exists(path))
      {
        return null;
      }

      var drive = new DriveInfo(path);
      return new StorageUsage { Name = name, TotalBytes = drive.TotalSize, FreeBytes = drive.AvailableFreeSpace };
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
    {
      return null;
    }
  }
}
