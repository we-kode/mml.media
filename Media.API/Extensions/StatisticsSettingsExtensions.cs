using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Evaluation;
using Media.Application.Models.Evaluation;

namespace Media.API.Extensions;

/// <summary>
/// Loads the <see cref="StatisticsStatus"/> from the settings of the server.
/// </summary>
public static class StatisticsSettingsExtensions
{
  /// <summary>
  /// Returns the settings of the statistics and the period with data.
  /// </summary>
  /// <param name="settings">Repository of the settings.</param>
  /// <param name="repository">Repository of the statistics.</param>
  public static StatisticsStatus LoadStatisticsStatus(this ISettingRepository settings, IStatisticsEvaluationRepository repository)
  {
    var (firstDay, firstYear) = repository.Range();
    return new StatisticsStatus
    {
      Enabled = StatisticsSettings.Enabled(settings.Get(StatisticsSettings.EnabledKey, string.Empty)),
      RetentionDays = StatisticsSettings.RetentionDays(settings.Get(StatisticsSettings.RetentionDaysKey, string.Empty)),
      Years = StatisticsSettings.Years(settings.Get(StatisticsSettings.YearsKey, string.Empty)),
      FirstDay = firstDay,
      FirstYear = firstYear,
    };
  }
}
