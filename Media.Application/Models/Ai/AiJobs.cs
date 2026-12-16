using System.Collections.Generic;

namespace Media.Application.Models.Ai;

/// <summary>
/// A page of AI jobs.
/// </summary>
public class AiJobs
{
  /// <summary>The total count of jobs.</summary>
  public int TotalCount { get; set; }

  /// <summary>The jobs of the page.</summary>
  public IList<AiJob> Items { get; set; } = [];
}
