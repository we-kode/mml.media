namespace Media.Application.Types.Evaluation;

/// <summary>
/// Rows and columns of a listening heatmap.
/// </summary>
public enum HeatmapLayout
{
  /// <summary>
  /// Rows are weekdays (0 is sunday), columns are hours of the day.
  /// </summary>
  WeekdayHour = 1,

  /// <summary>
  /// Rows are months (1 is january), columns are weekdays (0 is sunday).
  /// </summary>
  MonthWeekday = 2,

  /// <summary>
  /// Rows are years, columns are months (1 is january).
  /// </summary>
  YearMonth = 3,
}
