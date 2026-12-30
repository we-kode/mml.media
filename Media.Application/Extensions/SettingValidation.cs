using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Application.Models.Evaluation;
using Media.Application.Models.Recordings;

namespace Media.Application.Extensions;

/// <summary>
/// Checks the values of settings saved by their key.
/// </summary>
public static class SettingValidation
{
  /// <summary>
  /// Returns whether the value can be saved. AI settings are only saved with the AI settings as a whole.
  /// </summary>
  /// <param name="key">Key of the setting.</param>
  /// <param name="value">The new value.</param>
  public static bool IsValid(string key, string value) =>
    !AiSettings.IsAiKey(key)
    && StatisticsSettings.IsValid(key, value)
    && (key != StorageWarning.SettingKey || StorageWarning.IsValid(value))
    && (key != UploadValidation.SettingKey || UploadValidation.Parse(value).HasValidFileNameFormat());
}
