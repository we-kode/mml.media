using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Livestreaming;

/// <summary>
/// Validates livestream sources and prevents, that pulled sources reach the server itself or internal services.
/// </summary>
public partial class LivestreamSourceValidator(LivestreamOptions options, Func<IEnumerable<(IPAddress Address, int PrefixLength)>>? ownNetworks = null) : ILivestreamSourceValidator
{
  private static readonly TimeSpan ResolveTimeout = TimeSpan.FromSeconds(3);
  private readonly Func<IEnumerable<(IPAddress Address, int PrefixLength)>> ownNetworks = ownNetworks ?? OwnNetworks;

  public async Task<string?> Validate(LivestreamSourceType type, LivestreamSource source, CancellationToken cancellationToken = default)
  {
    if (type.IsLocal())
    {
      if (string.IsNullOrEmpty(source.Device) || !DevicePattern().IsMatch(source.Device))
      {
        return LivestreamErrors.InvalidDevice;
      }

      var inputs = source.Inputs ?? [];
      return inputs.Count is < 1 or > 2 || inputs.Distinct().Count() != inputs.Count || inputs.Any(i => i is < 1 or > 64) ? LivestreamErrors.InvalidInputs : null;
    }

    if (!type.IsPull())
    {
      return null;
    }

    if (!Uri.TryCreate(source.Url, UriKind.Absolute, out var uri)
      || !type.AllowedSchemes().Contains(uri.Scheme)
      || !string.IsNullOrEmpty(uri.UserInfo)
      || !string.IsNullOrEmpty(uri.Fragment))
    {
      return LivestreamErrors.InvalidUrl;
    }

    if (type == LivestreamSourceType.ChannelServer && (string.IsNullOrEmpty(source.Channel) || !ChannelPattern().IsMatch(source.Channel)))
    {
      return LivestreamErrors.InvalidChannel;
    }

    if ((source.HeaderName != null && source.QueryName != null)
      || (source.HeaderName != null && !TokenNamePattern().IsMatch(source.HeaderName))
      || (source.QueryName != null && !TokenNamePattern().IsMatch(source.QueryName)))
    {
      return LivestreamErrors.InvalidTokenName;
    }

    return await IsAllowedHost(uri.IdnHost, cancellationToken).ConfigureAwait(false) ? null : LivestreamErrors.ForbiddenHost;
  }

  /// <summary>
  /// Checks the host name against the configured host lists and all its addresses with <see cref="IsAllowedAddress"/>.
  /// A host, which can not be resolved, is allowed when it is stored, because the source may be offline.
  /// </summary>
  /// <param name="host">The host name or address.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>True, if sources may use the host.</returns>
  public async Task<bool> IsAllowedHost(string host, CancellationToken cancellationToken = default)
  {
    var addresses = await Resolve(host, cancellationToken).ConfigureAwait(false);
    return addresses != null && (addresses.Length == 0 || addresses.All(IsAllowedAddress));
  }

  /// <summary>
  /// Resolves the host right before a connection and returns an address, which may be connected instead of the host name.
  /// Using the returned address prevents, that a changed name resolution reaches a forbidden address.
  /// </summary>
  /// <param name="host">The host name or address.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>An allowed address or null, if the host is not allowed or can not be resolved.</returns>
  public async Task<IPAddress?> ResolveAllowed(string host, CancellationToken cancellationToken = default)
  {
    var addresses = await Resolve(host, cancellationToken).ConfigureAwait(false);
    return addresses is { Length: > 0 } && addresses.All(IsAllowedAddress) ? addresses[0] : null;
  }

  private async Task<IPAddress[]?> Resolve(string host, CancellationToken cancellationToken)
  {
    host = host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
    if (options.DeniedHosts.Any(pattern => Matches(host, pattern))
      || (options.AllowedHosts.Count > 0 && !options.AllowedHosts.Any(pattern => Matches(host, pattern))))
    {
      return null;
    }

    if (IPAddress.TryParse(host, out var address))
    {
      return [address];
    }

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(ResolveTimeout);
    try
    {
      return await Dns.GetHostAddressesAsync(host, timeout.Token).ConfigureAwait(false);
    }
    catch (Exception e) when (e is SocketException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
    {
      return [];
    }
  }

  /// <summary>
  /// Returns whether sources may connect to the address. Loopback, unspecified, link local and multicast addresses
  /// and, if configured, addresses of the networks of the server are not allowed. Private networks are allowed.
  /// </summary>
  /// <param name="address">The address to check.</param>
  /// <returns>True, if sources may use the address.</returns>
  public bool IsAllowedAddress(IPAddress address)
  {
    if (address.IsIPv4MappedToIPv6)
    {
      address = address.MapToIPv4();
    }

    if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)
      || address.IsIPv6LinkLocal || address.IsIPv6Multicast)
    {
      return false;
    }

    if (address.AddressFamily == AddressFamily.InterNetwork)
    {
      var bytes = address.GetAddressBytes();
      if (bytes[0] == 0 || (bytes[0] == 169 && bytes[1] == 254) || bytes[0] >= 224)
      {
        return false;
      }
    }

    return !options.DenyOwnNetworks || !ownNetworks().Any(network => InNetwork(address, network.Address, network.PrefixLength));
  }

  private static bool Matches(string host, string pattern) =>
    Regex.IsMatch(host, $"^{Regex.Escape(pattern.ToLowerInvariant()).Replace("\\*", ".*")}$", RegexOptions.None, TimeSpan.FromMilliseconds(100));

  private static bool InNetwork(IPAddress address, IPAddress network, int prefixLength)
  {
    if (network.IsIPv4MappedToIPv6)
    {
      network = network.MapToIPv4();
    }

    if (address.AddressFamily != network.AddressFamily)
    {
      return false;
    }

    var addressBytes = address.GetAddressBytes();
    var networkBytes = network.GetAddressBytes();
    for (var bit = 0; bit < Math.Min(prefixLength, addressBytes.Length * 8); bit++)
    {
      var mask = 0x80 >> (bit % 8);
      if ((addressBytes[bit / 8] & mask) != (networkBytes[bit / 8] & mask))
      {
        return false;
      }
    }

    return true;
  }

  private static IEnumerable<(IPAddress, int)> OwnNetworks() =>
    NetworkInterface.GetAllNetworkInterfaces()
      .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
      .SelectMany(n => n.GetIPProperties().UnicastAddresses)
      .Select(a => (a.Address, a.PrefixLength));

  [GeneratedRegex(@"^[A-Za-z0-9_.:,=\-]{1,100}$")]
  private static partial Regex DevicePattern();

  [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,64}$")]
  private static partial Regex ChannelPattern();

  [GeneratedRegex(@"^[A-Za-z0-9_.\-]{1,64}$")]
  private static partial Regex TokenNamePattern();
}
