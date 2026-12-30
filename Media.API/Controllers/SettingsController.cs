using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Application.Models.Evaluation;
using Media.Application.Models.Federation;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Application.Constants.Roles.Admin)]
public class SettingsController(ISettingRepository settingsRepository, IConfiguration configuration, IAuthorizationClient authClient) : ControllerBase
{
  private static readonly Dictionary<string, string> defaultStoragePaths = new() { { "Records", "/records" }, { "Data", "/" } };

  /// <summary>
  /// Returns available settings.
  /// </summary>
  [HttpGet]
  public Settings Get()
  {
    return settingsRepository.Get();
  }

  /// <summary>
  /// Returns the usage of the configured storages and the threshold from which admins are warned to extend them.
  /// Storages whose path is not available are left out. The connected backup folder is added.
  /// </summary>
  [HttpGet("storage")]
  [RequirePermission(Permissions.Settings.Storage)]
  public async Task<StorageResponse> GetStorage([FromServices] IBackupService backupService)
  {
    var paths = configuration.GetSection("Storage:Paths").Get<Dictionary<string, string>>();
    var storages = (paths is { Count: > 0 } ? paths : defaultStoragePaths)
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
      WarningThresholdPercent = StorageWarning.Percent(settingsRepository.Get(StorageWarning.SettingKey, string.Empty))
    };
  }

  /// <summary>
  /// Returns available settings.
  /// </summary>
  [HttpGet("{key}")]
  public string Get([FromRoute] string key)
  {
    if (AiSettings.IsAiKey(key))
    {
      return string.Empty;
    }

    return settingsRepository.Get(key, string.Empty);
  }

  /// <summary>
  /// Saves the settings.
  /// </summary>
  /// <param name="key">Key of setting to save.</param>
  /// <param name="value">value to save.</param>
  /// <response code="400">If an invalid regular expression for file names, storage warning threshold or statistics setting or an AI setting is passed. AI settings are only stored by the AI settings endpoint.</response>
  /// <response code="403">If the admin may not change the setting.</response>
  [HttpPost("{key}")]
  public async Task<IActionResult> Post([FromRoute] string key, [FromBody] ValueRequest value)
  {
    if (!await HttpContext.HasPermission(authClient, RequiredPermission(key)))
    {
      return Forbid();
    }

    if ((key == StorageWarning.SettingKey && !StorageWarning.IsValid(value.Value)) || !StatisticsSettings.IsValid(key, value.Value) || AiSettings.IsAiKey(key)
      || (key == UploadValidation.SettingKey && !UploadValidation.Parse(value.Value).HasValidFileNameFormat()))
    {
      return BadRequest();
    }

    settingsRepository.Save(key, value.Value);
    return Ok();
  }

  /// <summary>
  /// Saves the settings.
  /// </summary>
  /// <param name="settings">Settings map.</param>
  [HttpPost]
  [RequirePermission(Permissions.Settings.Compression)]
  public IActionResult Post([FromBody] SettingsRequest settings)
  {
    settingsRepository.Save(new Settings
    {
      CompressionRate = settings.CompressionRate
    });
    return Ok();
  }

  private static string RequiredPermission(string key) => key switch
  {
    UploadValidation.SettingKey => Permissions.Settings.UploadValidation,
    AuditRetention.SettingKey => Permissions.Settings.Federation,
    StorageWarning.SettingKey => Permissions.Settings.Storage,
    StatisticsSettings.EnabledKey or StatisticsSettings.RetentionDaysKey or StatisticsSettings.YearsKey or StatisticsSettings.RolledUpYearKey => Permissions.Settings.Statistics,
    _ => Permissions.FullAccess,
  };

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
