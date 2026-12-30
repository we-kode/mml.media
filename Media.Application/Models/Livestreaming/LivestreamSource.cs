using System.Collections.Generic;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Settings of the source of a livestream without credentials.
/// </summary>
public class LivestreamSource
{
  /// <summary>
  /// Address of a pulled source without credentials or the base address of a channel server.
  /// </summary>
  public string? Url { get; set; }

  /// <summary>
  /// Name of the sound card or virtual sound card of the server, e.g. hw:1,0.
  /// </summary>
  public string? Device { get; set; }

  /// <summary>
  /// Inputs of the device starting with 1. One input is sent as mono, two inputs as stereo.
  /// </summary>
  public List<int>? Inputs { get; set; }

  /// <summary>
  /// Id of the channel of a channel server.
  /// </summary>
  public string? Channel { get; set; }

  /// <summary>
  /// Name of the http header, which carries the token of a pulled source. Without header and query name the token is sent as bearer token.
  /// </summary>
  public string? HeaderName { get; set; }

  /// <summary>
  /// Name of the query parameter, which carries the token of a pulled source.
  /// </summary>
  public string? QueryName { get; set; }

  /// <summary>
  /// Whether a pulled source is only connected while somebody listens.
  /// </summary>
  public bool OnDemand { get; set; }
}
