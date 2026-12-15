namespace Media.Application.Models.Statistics;

/// <summary>
/// A cell of a listening heatmap.
/// </summary>
public class StatisticsHeatmapCell
{
  /// <summary>
  /// Row of the cell, see the heatmap layout.
  /// </summary>
  public int Row { get; set; }

  /// <summary>
  /// Column of the cell, see the heatmap layout.
  /// </summary>
  public int Column { get; set; }

  /// <summary>
  /// Number of plays.
  /// </summary>
  public long Plays { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }

  /// <summary>
  /// Average number of different listeners per hour or per day of the cell.
  /// </summary>
  public double AverageListeners { get; set; }

  /// <summary>
  /// Average number of different livestream listeners per hour or per day of the cell with livestream listeners.
  /// </summary>
  public double AverageLivestreamListeners { get; set; }
}
