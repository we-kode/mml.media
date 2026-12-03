using System;
using System.Collections.Generic;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Plays of one genre per bucket of a <see cref="StatisticsGenreTrend"/>.
/// </summary>
public class StatisticsGenreSeries
{
  /// <summary>
  /// Id of the genre.
  /// </summary>
  public Guid Id { get; set; }

  /// <summary>
  /// Name of the genre.
  /// </summary>
  public string Name { get; set; } = string.Empty;

  /// <summary>
  /// Plays per bucket.
  /// </summary>
  public IList<long> Plays { get; set; } = [];
}
