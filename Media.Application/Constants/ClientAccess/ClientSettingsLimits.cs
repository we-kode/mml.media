namespace Media.Application.Constants.ClientAccess;

/// <summary>
/// Limits of the personal settings of a client.
/// </summary>
public static class ClientSettingsLimits
{
  /// <summary>
  /// Largest size of the settings in bytes.
  /// </summary>
  public const int Size = 16 * 1024;

  /// <summary>
  /// Largest size of a request with settings in bytes, which leaves room for the transfer revision and escaped characters.
  /// </summary>
  public const int RequestSize = 4 * Size;

  /// <summary>
  /// Largest number of categories.
  /// </summary>
  public const int Categories = 20;

  /// <summary>
  /// Largest length of a category name.
  /// </summary>
  public const int CategoryLength = 50;
}
