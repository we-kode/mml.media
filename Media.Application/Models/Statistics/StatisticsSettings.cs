using System.Collections.Generic;
using System.Linq;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Keys, defaults and allowed values of the settings of the listening statistics.
/// </summary>
public static class StatisticsSettings
{
  /// <summary>
  /// Key of the setting which enables the recording of statistics.
  /// </summary>
  public const string EnabledKey = "StatisticsEnabled";

  /// <summary>
  /// Key of the setting which stores how many days the daily counters are kept.
  /// </summary>
  public const string RetentionDaysKey = "StatisticsRetentionDays";

  /// <summary>
  /// Key of the setting which stores how many years the yearly counters are kept.
  /// </summary>
  public const string YearsKey = "StatisticsYears";

  /// <summary>
  /// Key of the setting which stores the last year whose daily counters were summed up.
  /// </summary>
  public const string RolledUpYearKey = "StatisticsRolledUpYear";

  /// <summary>
  /// Days the daily counters are kept if no valid value is stored.
  /// </summary>
  public const int DefaultRetentionDays = 400;

  /// <summary>
  /// Years the yearly counters are kept if no valid value is stored.
  /// </summary>
  public const int DefaultYears = 5;

  /// <summary>
  /// The selectable retentions of the daily counters in days.
  /// </summary>
  public static readonly IReadOnlyList<int> AllowedRetentionDays = [90, 180, 365, 400, 800];

  /// <summary>
  /// The selectable retentions of the yearly counters in years.
  /// </summary>
  public static readonly IReadOnlyList<int> AllowedYears = [1, 2, 3, 5, 10];

  /// <summary>
  /// Returns whether statistics are recorded. Statistics are enabled unless the value is "false".
  /// </summary>
  /// <param name="value">The stored setting value.</param>
  public static bool Enabled(string? value) => !bool.TryParse(value, out var enabled) || enabled;

  /// <summary>
  /// Returns the retention of the daily counters in days of the stored setting value.
  /// </summary>
  /// <param name="value">The stored setting value.</param>
  public static int RetentionDays(string? value) => Parse(value, AllowedRetentionDays, DefaultRetentionDays);

  /// <summary>
  /// Returns the retention of the yearly counters in years of the stored setting value.
  /// </summary>
  /// <param name="value">The stored setting value.</param>
  public static int Years(string? value) => Parse(value, AllowedYears, DefaultYears);

  /// <summary>
  /// Returns whether the value may be stored for the given statistics setting key. Keys of other settings are always valid.
  /// </summary>
  /// <param name="key">Key of the setting.</param>
  /// <param name="value">Value to store.</param>
  public static bool IsValid(string key, string? value) => key switch
  {
    EnabledKey => bool.TryParse(value, out _),
    RetentionDaysKey => int.TryParse(value, out var days) && AllowedRetentionDays.Contains(days),
    YearsKey => int.TryParse(value, out var years) && AllowedYears.Contains(years),
    RolledUpYearKey => false,
    _ => true,
  };

  private static int Parse(string? value, IReadOnlyList<int> allowed, int fallback) =>
    int.TryParse(value, out var parsed) && allowed.Contains(parsed) ? parsed : fallback;
}
