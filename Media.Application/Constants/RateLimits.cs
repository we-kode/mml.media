using System;
using System.Collections.Generic;

namespace Media.Application.Constants;

/// <summary>
/// Names and limits of the rate limiting policies.
/// </summary>
public static class RateLimits
{
  /// <summary>
  /// Limits the favorite requests of a client.
  /// </summary>
  public const string Favorites = "Favorites";

  /// <summary>
  /// Limits how often a client deletes its favorites from the server.
  /// </summary>
  public const string FavoritesReset = "FavoritesReset";

  /// <summary>
  /// Limits how often a client reports plays for the statistics.
  /// </summary>
  public const string Statistics = "Statistics";

  /// <summary>
  /// Limits the requests of a client for its personal settings.
  /// </summary>
  public const string ClientSettings = "ClientSettings";

  /// <summary>
  /// Limits how often a client requests the data stored about it.
  /// </summary>
  public const string ClientData = "ClientData";

  /// <summary>
  /// Number of requests a client may send within the time window of each policy.
  /// </summary>
  public static readonly IReadOnlyDictionary<string, (int Permits, TimeSpan Window)> Policies = new Dictionary<string, (int, TimeSpan)>
  {
    [Favorites] = (300, TimeSpan.FromMinutes(1)),
    [FavoritesReset] = (10, TimeSpan.FromHours(1)),
    [Statistics] = (60, TimeSpan.FromMinutes(1)),
    [ClientSettings] = (30, TimeSpan.FromMinutes(1)),
    [ClientData] = (3, TimeSpan.FromMinutes(10)),
  };
}
