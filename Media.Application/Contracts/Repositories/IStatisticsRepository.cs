using Media.Application.Models.Statistics;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories;

/// <summary>
/// Records the anonymous listening statistics. Only counters per day, hour and year are stored, never single plays or clients.
/// </summary>
public interface IStatisticsRepository
{
  /// <summary>
  /// Adds the plays to the counters. Plays of unknown records or livestreams are ignored, listened times are limited to the duration of the record.
  /// </summary>
  /// <param name="plays">Validated plays.</param>
  Task Add(IList<PlayReport> plays);

  /// <summary>
  /// Stores the numbers of different listeners of hours and days. A stored higher number is kept.
  /// </summary>
  /// <param name="counts">Listeners of hours and of their days.</param>
  Task SetListeners(IList<ListenerCount> counts);

  /// <summary>
  /// Sums the daily counters of all finished years up to the given year, which were not summed up before, into yearly counters.
  /// </summary>
  /// <param name="lastYear">Last year to sum up.</param>
  /// <returns>Number of summed up years.</returns>
  Task<int> Rollup(int lastYear);

  /// <summary>
  /// Deletes daily counters before the given day whose year was summed up, and yearly counters before the given year.
  /// </summary>
  /// <param name="firstDay">First day whose daily counters are kept.</param>
  /// <param name="firstYear">First year whose yearly counters are kept.</param>
  Task Cleanup(DateOnly firstDay, int firstYear);
}
