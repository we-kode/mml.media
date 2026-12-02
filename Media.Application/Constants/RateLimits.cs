namespace Media.Application.Constants;

/// <summary>
/// Names of the rate limiting policies.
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
}
