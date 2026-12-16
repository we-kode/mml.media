using Media.Application.Constants;

namespace Media.API.Contracts;

/// <summary>
/// Request of a page of the pending, running and failed AI jobs, oldest first.
/// </summary>
public class AiJobsRequest
{
  /// <summary>Whether only failed jobs are returned.</summary>
  public bool FailedOnly { get; set; }

  /// <summary>Text the title of the record contains or null.</summary>
  public string? Filter { get; set; }

  /// <summary>Offset of the page.</summary>
  public int Skip { get; set; } = List.Skip;

  /// <summary>Size of the page, at most <see cref="List.Take"/>.</summary>
  public int Take { get; set; } = List.Take;
}
