namespace Media.Application.Models;

/// <summary>
/// The usage in percent of a storage from which admins are warned to extend it.
/// </summary>
public static class StorageWarning
{
  /// <summary>
  /// Key of the setting which stores the threshold in percent.
  /// </summary>
  public const string SettingKey = "StorageWarningThreshold";

  /// <summary>
  /// Threshold in percent used if no valid value is stored.
  /// </summary>
  public const int DefaultPercent = 90;

  /// <summary>
  /// Lowest selectable threshold in percent.
  /// </summary>
  public const int MinPercent = 50;

  /// <summary>
  /// Highest selectable threshold in percent.
  /// </summary>
  public const int MaxPercent = 99;

  /// <summary>
  /// Returns whether the value is a selectable threshold.
  /// </summary>
  /// <param name="value">The value to check.</param>
  public static bool IsValid(string? value)
  {
    return int.TryParse(value, out var percent) && percent >= MinPercent && percent <= MaxPercent;
  }

  /// <summary>
  /// Returns the threshold in percent of the stored setting value.
  /// </summary>
  /// <param name="value">The stored setting value.</param>
  /// <returns>The threshold in percent or <see cref="DefaultPercent"/> if the value is missing or invalid.</returns>
  public static int Percent(string? value)
  {
    return IsValid(value) ? int.Parse(value!) : DefaultPercent;
  }
}
