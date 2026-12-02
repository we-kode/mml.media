namespace Media.DBContext.Constants;

/// <summary>
/// Limits of the favorites of a client.
/// </summary>
public static class FavoriteLimits
{
  /// <summary>
  /// Maximum number of lists of a client.
  /// </summary>
  public const int Lists = 1000;

  /// <summary>
  /// Maximum number of entries of all lists of a client.
  /// </summary>
  public const int Entries = 50000;

  /// <summary>
  /// Maximum length of a list name.
  /// </summary>
  public const int Name = 200;

  /// <summary>
  /// Maximum length of a record checksum.
  /// </summary>
  public const int Checksum = 128;

  /// <summary>
  /// Maximum length of a record title.
  /// </summary>
  public const int Title = 300;
}
