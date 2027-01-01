using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Media.Application.Extensions;

/// <summary>
/// Classifies livestream source types and separates credentials from source urls.
/// </summary>
public static partial class LivestreamSourceExtensions
{
  private const string Redacted = "***";

  private static readonly string[] CredentialParameters = ["token", "access_token", "apikey", "api_key", "key", "auth", "password", "pass", "passphrase", "secret", "jwt", "sig", "signature", "client_secret"];

  private const string CredentialParameterPrefix = "x-amz-";

  /// <summary>
  /// Returns whether the source is pulled by the server from an url.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>True for pulled sources.</returns>
  public static bool IsPull(this LivestreamSourceType type) =>
    type is LivestreamSourceType.HttpPull or LivestreamSourceType.ChannelServer or LivestreamSourceType.WebRtcPull or LivestreamSourceType.RtspSrtPull;

  /// <summary>
  /// Returns whether encoders send to the livestream.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>True for sources, which send to the server.</returns>
  public static bool IsPush(this LivestreamSourceType type) =>
    type is LivestreamSourceType.WebRtcPush or LivestreamSourceType.RtspSrtRtmpPush or LivestreamSourceType.IcecastPush;

  /// <summary>
  /// Returns whether the source is a sound card of the server.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>True for sound cards and virtual sound cards.</returns>
  public static bool IsLocal(this LivestreamSourceType type) =>
    type is LivestreamSourceType.LocalInput or LivestreamSourceType.VirtualInput;

  /// <summary>
  /// Returns whether the source sends only audio, so a livestream of this type can not be a video.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>True for sound cards, channel servers and broadcast software sending like to Icecast.</returns>
  public static bool IsAudioOnly(this LivestreamSourceType type) =>
    type.IsLocal() || type is LivestreamSourceType.ChannelServer or LivestreamSourceType.IcecastPush;

  /// <summary>
  /// Returns the url schemes a pulled source may use.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>The allowed schemes or an empty list for sources without url.</returns>
  public static string[] AllowedSchemes(this LivestreamSourceType type) => type switch
  {
    LivestreamSourceType.HttpPull or LivestreamSourceType.ChannelServer or LivestreamSourceType.WebRtcPull => ["http", "https"],
    LivestreamSourceType.RtspSrtPull => ["rtsp", "rtsps", "srt"],
    _ => [],
  };

  /// <summary>
  /// Moves user name, password and all credential query parameters of an url into credentials.
  /// </summary>
  /// <param name="url">The url, which may contain credentials.</param>
  /// <returns>The url without credentials and the credentials or null, if the url is no absolute url.</returns>
  public static (LivestreamSource Source, LivestreamSecret Secret)? SplitCredentials(string? url)
  {
    if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
    {
      return null;
    }

    var secret = new LivestreamSecret();
    var source = new LivestreamSource();
    if (!string.IsNullOrEmpty(uri.UserInfo))
    {
      var separator = uri.UserInfo.IndexOf(':');
      secret.Username = Uri.UnescapeDataString(separator < 0 ? uri.UserInfo : uri.UserInfo[..separator]);
      secret.Password = separator < 0 ? null : Uri.UnescapeDataString(uri.UserInfo[(separator + 1)..]);
    }

    var parameters = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
    var kept = parameters.Where(p => !IsCredentialParameter(p)).ToArray();
    var credentials = parameters.Where(IsCredentialParameter).ToArray();
    secret.Query = credentials.Length == 0 ? null : string.Join('&', credentials);

    source.Url = new UriBuilder(uri) { UserName = string.Empty, Password = string.Empty, Query = string.Join('&', kept) }.Uri.AbsoluteUri;
    return (source, secret);
  }

  /// <summary>
  /// Removes credentials from a text before it is logged or shown, e.g. an error message of a source.
  /// </summary>
  /// <param name="text">The text to redact.</param>
  /// <param name="secret">Known credentials, which are replaced wherever they occur.</param>
  /// <returns>The text without credentials.</returns>
  public static string Redact(string? text, LivestreamSecret? secret = null)
  {
    if (string.IsNullOrEmpty(text))
    {
      return string.Empty;
    }

    var queryValues = (secret?.Query ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p[(p.IndexOf('=') + 1)..]);
    foreach (var value in new[] { secret?.Password, secret?.Token, secret?.Username }.Concat(queryValues).Where(v => v?.Length >= 3))
    {
      text = text.Replace(value!, Redacted, StringComparison.Ordinal);
      text = text.Replace(Uri.EscapeDataString(value!), Redacted, StringComparison.Ordinal);
    }

    text = UserInfoPattern().Replace(text, $"${{scheme}}{Redacted}@");
    text = CredentialParameterPattern().Replace(text, $"${{name}}{Redacted}");
    return AuthorizationPattern().Replace(text, $"${{name}}{Redacted}");
  }

  private static bool IsCredentialParameter(string parameter)
  {
    var separator = parameter.IndexOf('=');
    var name = separator > 0 ? Uri.UnescapeDataString(parameter[..separator]) : string.Empty;
    return name.Length > 0 && (CredentialParameters.Contains(name, StringComparer.OrdinalIgnoreCase) || name.StartsWith(CredentialParameterPrefix, StringComparison.OrdinalIgnoreCase));
  }

  [GeneratedRegex(@"(?<scheme>[a-zA-Z][a-zA-Z0-9+.\-]*://)[^/\s@]+@")]
  private static partial Regex UserInfoPattern();

  [GeneratedRegex(@"(?<name>[?&](token|access_token|apikey|api_key|key|auth|password|pass|passphrase|secret|jwt|sig|signature|client_secret|x-amz-[a-z0-9-]+)=)[^&\s""']+", RegexOptions.IgnoreCase)]
  private static partial Regex CredentialParameterPattern();

  [GeneratedRegex(@"(?<name>\b(Bearer|Basic)\s+)[A-Za-z0-9\-._~+/=]+", RegexOptions.IgnoreCase)]
  private static partial Regex AuthorizationPattern();
}
