using Media.Application.Constants.Evaluation;
using Media.Application.Models.Evaluation;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Media.API.Services.Evaluation;

/// <summary>
/// Keeps the reported plays in memory until the statistics worker adds them to the counters.
/// </summary>
public class PlayBuffer
{
  private readonly Lock sync = new();
  private List<PlayReport> plays = [];

  /// <summary>
  /// Adds validated plays up to <see cref="StatisticsLimits.MaxBufferedPlays"/> buffered plays, further plays are dropped.
  /// </summary>
  /// <param name="reported">The validated plays.</param>
  public void Add(IEnumerable<PlayReport> reported)
  {
    lock (sync)
    {
      plays.AddRange(reported.Take(StatisticsLimits.MaxBufferedPlays - plays.Count));
    }
  }

  /// <summary>
  /// Puts taken plays, which could not be written, back before the plays added since.
  /// </summary>
  /// <param name="taken">The plays returned by <see cref="Take"/>.</param>
  public void Return(IList<PlayReport> taken)
  {
    lock (sync)
    {
      plays.InsertRange(0, taken);
      if (plays.Count > StatisticsLimits.MaxBufferedPlays)
      {
        plays.RemoveRange(StatisticsLimits.MaxBufferedPlays, plays.Count - StatisticsLimits.MaxBufferedPlays);
      }
    }
  }

  /// <summary>
  /// Returns and removes all buffered plays.
  /// </summary>
  public IList<PlayReport> Take()
  {
    lock (sync)
    {
      var taken = plays;
      plays = [];
      return taken;
    }
  }
}
