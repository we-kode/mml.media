using Media.Application.Models.Statistics;
using Xunit;

namespace Media.Test.Statistics;

public class StatisticsSettingsTests
{
  [Theory]
  [InlineData(null, true)]
  [InlineData("", true)]
  [InlineData("true", true)]
  [InlineData("False", false)]
  public void Enabled_IsTrueUnlessDisabled(string? value, bool expected) => Assert.Equal(expected, StatisticsSettings.Enabled(value));

  [Theory]
  [InlineData("90", 90)]
  [InlineData("400", 400)]
  [InlineData("800", 800)]
  [InlineData("12", StatisticsSettings.DefaultRetentionDays)]
  [InlineData(null, StatisticsSettings.DefaultRetentionDays)]
  public void RetentionDays_FallsBackToTheDefault(string? value, int expected) => Assert.Equal(expected, StatisticsSettings.RetentionDays(value));

  [Theory]
  [InlineData("10", 10)]
  [InlineData("4", StatisticsSettings.DefaultYears)]
  public void Years_FallsBackToTheDefault(string? value, int expected) => Assert.Equal(expected, StatisticsSettings.Years(value));

  [Theory]
  [InlineData(StatisticsSettings.EnabledKey, "false", true)]
  [InlineData(StatisticsSettings.EnabledKey, "no", false)]
  [InlineData(StatisticsSettings.RetentionDaysKey, "180", true)]
  [InlineData(StatisticsSettings.RetentionDaysKey, "7", false)]
  [InlineData(StatisticsSettings.YearsKey, "5", true)]
  [InlineData(StatisticsSettings.YearsKey, "100", false)]
  [InlineData(StatisticsSettings.RolledUpYearKey, "2030", false)]
  [InlineData("CompressionRate", "anything", true)]
  public void IsValid_ChecksOnlyStatisticsKeys(string key, string value, bool expected) => Assert.Equal(expected, StatisticsSettings.IsValid(key, value));
}
