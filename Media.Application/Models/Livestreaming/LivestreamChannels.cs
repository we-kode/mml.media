using System.Collections.Generic;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// One chunk of the channels of a channel server.
/// </summary>
public class LivestreamChannels
{
  /// <summary>
  /// The total count of channels matching the filter.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// One chunk of loaded channels.
  /// </summary>
  public IList<LivestreamChannel> Items { get; set; } = [];
}
