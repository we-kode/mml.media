using Media.Application.Types.Backup;
using System.Text.Json;

namespace Media.Application.Models.Backup;

/// <summary>
/// Settings of the backup of records.
/// </summary>
public record BackupSettings
{
  /// <summary>
  /// Key of the setting, which stores the settings as json.
  /// </summary>
  public const string SettingKey = "BackupSettings";

  /// <summary>
  /// The rule for new files. It is an example, until an admin saves an own one.
  /// </summary>
  public BackupRule Rule { get; init; } = new()
  {
    Folders = [[new() { Type = BackupPartType.Year }, Text("-"), new() { Type = BackupPartType.Month, Digits = 2 }, Text("-"), new() { Type = BackupPartType.Day, Digits = 2 }]],
    FileName = [new() { Type = BackupPartType.TrackNumber, Digits = 3 }, Text(" "), new() { Type = BackupPartType.Title }],
  };

  /// <summary>
  /// Reads the setting. The defaults are used, if it is missing or not valid.
  /// </summary>
  /// <param name="setting">The stored setting.</param>
  public static BackupSettings Parse(string? setting)
  {
    try
    {
      return string.IsNullOrWhiteSpace(setting) || JsonSerializer.Deserialize<BackupSettings>(setting, JsonSerializerOptions.Web) is not { Rule: { } rule } settings || !rule.IsValid()
        ? new()
        : settings;
    }
    catch (JsonException)
    {
      return new();
    }
  }

  private static BackupPart Text(string text) => new() { Type = BackupPartType.Text, Text = text };
}
