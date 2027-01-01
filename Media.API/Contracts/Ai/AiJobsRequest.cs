using Media.Application.Constants;
using Media.Application.Types.Ai;
using System.Collections.Generic;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request of a page of the pending, running and failed AI jobs, oldest first.
/// </summary>
public class AiJobsRequest
{
  /// <summary>Whether only failed jobs are returned. Used, if no <see cref="States"/> are given.</summary>
  public bool FailedOnly { get; set; }

  /// <summary>States of the returned jobs or null for all.</summary>
  public List<AiJobState>? States { get; set; }

  /// <summary>Steps of the returned jobs or null for all.</summary>
  public List<AiJobStep>? Steps { get; set; }

  /// <summary>Text the title of the record contains or null.</summary>
  public string? Filter { get; set; }

  /// <summary>Offset of the page.</summary>
  public int Skip { get; set; } = List.Skip;

  /// <summary>Size of the page, at most <see cref="List.Take"/>.</summary>
  public int Take { get; set; } = List.Take;
}
