using Media.Application.Types.Ai;
using System;
using System.Collections.Generic;

namespace Media.Application.Models.Ai;

/// <summary>
/// Filter of the list of AI jobs. Empty lists do not filter.
/// </summary>
public class AiJobFilter
{
  /// <summary>
  /// States of the returned jobs.
  /// </summary>
  public IReadOnlyCollection<AiJobState> States { get; init; } = [];

  /// <summary>
  /// Steps of the returned jobs.
  /// </summary>
  public IReadOnlyCollection<AiJobStep> Steps { get; init; } = [];

  /// <summary>
  /// Records whose jobs are running.
  /// </summary>
  public IReadOnlyCollection<Guid> Running { get; init; } = [];

  /// <summary>
  /// Text the title of the record contains or null.
  /// </summary>
  public string? Text { get; init; }
}
