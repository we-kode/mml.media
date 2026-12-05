using System.Collections.Generic;

namespace Media.Application.Models.Options;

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
