using System.Collections.Generic;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Options of livestreams, which are configured in the section <c>Livestreams</c> of the appsettings.
/// </summary>
public class LivestreamOptions
{
  /// <summary>
  /// Name of the section in the appsettings.
  /// </summary>
  public const string Section = "Livestreams";

  /// <summary>
  /// Folder of the keys, which encrypt the credentials of sources. It belongs into the backup, separated from the database backup.
  /// </summary>
  public string KeysPath { get; set; } = "/secrets/livestreams";

  /// <summary>
  /// File of the secret, which encrypts the keys in <see cref="KeysPath"/>, if no secret is configured in LIVESTREAM_KEY_SECRET_FILE.
  /// It is created on the first start and must be in another folder than the keys.
  /// </summary>
  public string GeneratedKeySecretPath { get; set; } = "/livestream-key/livestream.secret";

  /// <summary>
  /// Host names, which sources may not use. '*' matches any part of a name.
  /// </summary>
  public List<string> DeniedHosts { get; set; } = ["localhost", "*.localhost", "wekode.mml.*"];

  /// <summary>
  /// Host names, which sources may only use. Empty allows all hosts, which are not denied. '*' matches any part of a name.
  /// </summary>
  public List<string> AllowedHosts { get; set; } = [];

  /// <summary>
  /// Whether sources may not use addresses of the networks the server is connected to, e.g. the internal docker network.
  /// </summary>
  public bool DenyOwnNetworks { get; set; } = true;
}
