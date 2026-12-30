namespace Media.Application.Constants.Evaluation;

/// <summary>
/// Limits of the reported plays and of the evaluations of the listening statistics. The admin app uses the same values for
/// <see cref="MinRatePlays"/> and <see cref="WeeklyGenreDays"/>.
/// </summary>
public static class StatisticsLimits
{
  /// <summary>
  /// Largest number of plays in one report.
  /// </summary>
  public const int MaxPlays = 50;

  /// <summary>
  /// Shortest listened time in seconds, which counts as a play.
  /// </summary>
  public const int MinSeconds = 10;

  /// <summary>
  /// Oldest start of a reported play in hours.
  /// </summary>
  public const int MaxAgeHours = 24;

  /// <summary>
  /// Longest listened time of one play in seconds, the same as <see cref="MaxAgeHours"/>.
  /// </summary>
  public const int MaxListenedSeconds = MaxAgeHours * 60 * 60;

  /// <summary>
  /// How many minutes the start of a reported play may lie in the future, to allow for clocks running ahead.
  /// </summary>
  public const int MaxClockSkewMinutes = 5;

  /// <summary>
  /// How many hours the listeners of an hour are kept in memory to count plays reported up to <see cref="MaxAgeHours"/> late.
  /// </summary>
  public const int ListenerKeepHours = MaxAgeHours + 2;

  /// <summary>
  /// Largest number of plays kept in memory until they are written. Further plays are dropped, e.g. while the database cannot be
  /// reached.
  /// </summary>
  public const int MaxBufferedPlays = 100_000;

  /// <summary>
  /// Largest number of days of a daily period.
  /// </summary>
  public const int MaxDays = 800;

  /// <summary>
  /// Largest number of years of a yearly period.
  /// </summary>
  public const int MaxYears = 20;

  /// <summary>
  /// Largest number of entries of a list.
  /// </summary>
  public const int MaxTake = 100;

  /// <summary>
  /// Largest number of genres of a genre trend.
  /// </summary>
  public const int MaxGenres = 12;

  /// <summary>
  /// Fewest plays of an entry, which is ranked by its share of skipped plays.
  /// </summary>
  public const int MinRatePlays = 5;

  /// <summary>
  /// Longest period in days, whose genre trend is split into weeks.
  /// </summary>
  public const int WeeklyGenreDays = 92;
}
