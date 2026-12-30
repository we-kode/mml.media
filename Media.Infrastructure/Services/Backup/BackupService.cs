using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Models.Backup;
using System.Text.Json;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Backup;

public class BackupService(IBackupTarget target, ISettingRepository settingRepository) : IBackupService
{
  private const string DriveKey = "BackupDrive";

  public string? ConnectedDrive => settingRepository.Get(DriveKey, string.Empty) is { Length: > 0 } drive ? drive : null;

  public Task<BackupTargetStatus> Status() => target.Check(ConnectedDrive);

  public async Task<BackupTargetStatus> Connect(bool replace)
  {
    var (status, drive) = await target.Connect(ConnectedDrive, replace).ConfigureAwait(false);
    if (drive != null)
    {
      settingRepository.Save(DriveKey, drive);
    }

    return status;
  }

  public void Disconnect() => settingRepository.Save(DriveKey, string.Empty);

  public BackupSettings Settings() => BackupSettings.Parse(settingRepository.Get(BackupSettings.SettingKey, string.Empty));

  public bool Save(BackupSettings settings)
  {
    if (settings.Rule?.IsValid() != true)
    {
      return false;
    }

    settingRepository.Save(BackupSettings.SettingKey, JsonSerializer.Serialize(settings, JsonSerializerOptions.Web));
    return true;
  }
}
