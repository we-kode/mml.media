using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Options;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace Media.API.Services;

/// <summary>
/// Decides, whether MediaMTX lets a client read or send a livestream or Media call its api.
/// Readers need a valid access token and must be admins or in a group of the livestream. Publishers need the credentials for sending of the livestream.
/// </summary>
public class MediaMtxAuthorizer(
  ILivestreamRepository repository,
  IAccessTokenValidator tokenValidator,
  IAuthorizationClient authClient,
  MediaMtxCredentials credentials,
  MediaMtxOptions options,
  ILogger<MediaMtxAuthorizer> logger,
  TimeProvider? timeProvider = null)
{
  /// <summary>
  /// Prefix of the paths of livestreams.
  /// </summary>
  public const string PathPrefix = "live/";

  /// <summary>
  /// Requests of one address per minute, above which all requests of the address are rejected.
  /// </summary>
  public const int RequestsPerMinute = 60;

  private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
  private static readonly ConcurrentDictionary<string, bool> rejectionsLogged = new();
  private static readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(ip =>
    RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions { PermitLimit = RequestsPerMinute, Window = TimeSpan.FromMinutes(1) }));

  /// <summary>
  /// Returns the path of a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The name of the path in MediaMTX.</returns>
  public static string PathOf(Guid id) => $"{PathPrefix}{id}";

  /// <summary>
  /// Returns the key of the rate limit of an address. IPv6 addresses are limited per /64 network, because a client can use any address of it.
  /// </summary>
  /// <param name="ip">The address of the client.</param>
  /// <returns>The address or the /64 network.</returns>
  internal static string Partition(string? ip)
  {
    if (!IPAddress.TryParse(ip, out var address))
    {
      return ip ?? string.Empty;
    }

    if (address.IsIPv4MappedToIPv6)
    {
      return address.MapToIPv4().ToString();
    }

    if (address.AddressFamily != AddressFamily.InterNetworkV6)
    {
      return address.ToString();
    }

    var bytes = address.GetAddressBytes();
    Array.Clear(bytes, 8, 8);
    return $"{new IPAddress(bytes)}/64";
  }

  /// <summary>
  /// Authenticates a request of MediaMTX.
  /// </summary>
  /// <param name="request">The request.</param>
  /// <param name="cancellationToken">Cancels the validation.</param>
  /// <returns>Whether the request is allowed and when the session ends at the latest.</returns>
  public async Task<(bool Allowed, DateTimeOffset? ExpireAt)> Authorize(MediaMtxAuthRequest request, CancellationToken cancellationToken = default)
  {
    if (request.Action == "api")
    {
      return (credentials.IsApi(request.User, request.Password), null);
    }

    var path = request.Path ?? string.Empty;
    var id = Guid.Empty;
    var validPath = path.StartsWith(PathPrefix, StringComparison.Ordinal) && Guid.TryParseExact(path[PathPrefix.Length..], "D", out id) && PathOf(id) == path;
    if (validPath && credentials.IsInternal(request.User, request.Password, path))
    {
      return (request.Action is "read" or "publish", null);
    }

    var partition = Partition(request.Ip);
    using var lease = limiter.AttemptAcquire(partition);
    if (!lease.IsAcquired)
    {
      if (rejectionsLogged.TryAdd(partition, true))
      {
        logger.LogWarning("Livestream requests of {Ip} are rejected for up to a minute, because it sent more than {Limit} requests per minute.", partition, RequestsPerMinute);
      }

      return (false, null);
    }

    rejectionsLogged.TryRemove(partition, out _);
    if (!validPath || !repository.Exists(id))
    {
      return (false, null);
    }

    var settings = repository.Load(id);
    if (!settings.Enabled)
    {
      return (false, null);
    }

    return request.Action switch
    {
      "publish" => (CanPublish(request, id, settings.SourceType.IsPush()), null),
      "read" => await CanRead(request, id, cancellationToken).ConfigureAwait(false)
        ? (true, time.GetUtcNow().AddHours(options.MaxSessionHours))
        : (false, null),
      _ => (false, null),
    };
  }

  private bool CanPublish(MediaMtxAuthRequest request, Guid id, bool isPush)
  {
    var password = string.IsNullOrEmpty(request.Token) ? request.Password : request.Token;
    var userMatches = string.IsNullOrEmpty(request.User) || request.User == LivestreamPushSecret.Username;
    var allowed = isPush && userMatches && LivestreamPushSecret.Verify(password, repository.LoadPushSecretHash(id));
    if (!allowed && !string.IsNullOrEmpty(password))
    {
      logger.LogWarning("Sending to livestream {Id} from {Ip} with {Protocol} was rejected.", id, request.Ip, request.Protocol);
    }

    return allowed;
  }

  private async Task<bool> CanRead(MediaMtxAuthRequest request, Guid id, CancellationToken cancellationToken)
  {
    var token = string.IsNullOrEmpty(request.Token) ? request.Password : request.Token;
    if (string.IsNullOrEmpty(token) || await tokenValidator.Validate(token, cancellationToken).ConfigureAwait(false) is not { } user)
    {
      return false;
    }

    if ((user.GetClaim(OpenIddictConstants.Claims.Role) ?? string.Empty).Contains(Roles.Admin, StringComparison.Ordinal))
    {
      return true;
    }

    var clientId = user.GetClaim(OpenIddictConstants.Claims.Subject);
    return !string.IsNullOrEmpty(clientId) && repository.IsInGroup(id, await authClient.GetGroups(clientId).ConfigureAwait(false) ?? []);
  }
}
