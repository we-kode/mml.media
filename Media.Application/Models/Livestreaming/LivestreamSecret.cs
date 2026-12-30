using System.Text.Json.Serialization;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Credentials of the source of a livestream. They are only stored encrypted and never returned by the api.
/// </summary>
public class LivestreamSecret
{
  /// <summary>
  /// User name of a source with basic or digest authentication.
  /// </summary>
  public string? Username { get; set; }

  /// <summary>
  /// Password of a source with basic or digest authentication or the passphrase of a SRT source.
  /// </summary>
  public string? Password { get; set; }

  /// <summary>
  /// Token or api key of a source.
  /// </summary>
  public string? Token { get; set; }

  /// <summary>
  /// Query parameters of the source url, which contain credentials, e.g. token=…&amp;sig=…. They are appended to the url, when the source is connected.
  /// </summary>
  public string? Query { get; set; }

  /// <summary>
  /// Whether no credential is set.
  /// </summary>
  [JsonIgnore]
  public bool IsEmpty => string.IsNullOrEmpty(Username) && string.IsNullOrEmpty(Password) && string.IsNullOrEmpty(Token) && string.IsNullOrEmpty(Query);
}
