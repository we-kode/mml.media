using System.Collections.Generic;

namespace Media.Application.Models;

/// <summary>
/// One chunk of the channels of an ecg stream instance.
/// </summary>
public class EcgChannels
{
  /// <summary>
  /// The total count of channels matching the filter.
  /// </summary>
  public int TotalCount { get; set; }

  /// <summary>
  /// One chunk of loaded channels.
  /// </summary>
  public IList<EcgChannel> Items { get; set; } = [];
}
