using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Decides, whether MediaMTX lets a client read or send a livestream or Media call its api.
/// Readers need a valid access token and must be admins or in a group of the livestream. Admitted readers are kept in the <see cref="LivestreamSessions"/>,
/// which limit the sessions per client. Publishers need the credentials for sending of the livestream.
/// </summary>
public class MediaMtxAuthorizer(
  ILivestreamRepository repository,
  IAccessTokenValidator tokenValidator,
  IAuthorizationClient authClient,
  MediaMtxCredentials credentials,
  MediaMtxOptions options,
  LivestreamSessions sessions,
  ILogger<MediaMtxAuthorizer> logger,
  ILivestreamDemand? demand = null,
  TimeProvider? timeProvider = null)
{
  /// <summary>
  /// Requests of one address per minute, above which all requests of the address are rejected.
  /// </summary>
  public const int RequestsPerMinute = 60;

  private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
  private static readonly ConcurrentDictionary<string, bool> rejectionsLogged = new();
  private static readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(ip =>
    RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions { PermitLimit = RequestsPerMinute, Window = TimeSpan.FromMinutes(1) }));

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
    var (validPath, id, ingest) = ParsePath(path);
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

    // encoders send with WHIP to the path of the livestream and with RTMP or SRT to its ingest path, which only Media reads
    var publishType = ingest ? LivestreamSourceType.RtspSrtRtmpPush : LivestreamSourceType.WebRtcPush;
    switch (request.Action)
    {
      case "publish":
        return (CanPublish(request, id, settings.SourceType == publishType), null);
      case "read" when !ingest && await CanRead(request, id, cancellationToken).ConfigureAwait(false) is { } reader:
        if (string.IsNullOrEmpty(request.Id) || !sessions.TryAdd(request.Id, request.Protocol ?? string.Empty, id, reader.ClientId, reader.Admin, reader.Groups, time.GetUtcNow()))
        {
          if (logger.IsEnabled(LogLevel.Information))
          {
            logger.LogInformation("Listening to livestream {Id} was rejected, because the client plays too many livestreams or holds no livestream hub connection.", id);
          }

          return (false, null);
        }

        if (settings.SourceType == LivestreamSourceType.HttpPull && settings.Source.OnDemand)
        {
          demand?.Demand(id);
        }

        return (true, time.GetUtcNow().AddHours(options.MaxSessionHours));
      default:
        return (false, null);
    }
  }

  /// <summary>
  /// Authenticates broadcast software, which sends a livestream like to an Icecast server.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="user">The sent user name.</param>
  /// <param name="password">The sent password.</param>
  /// <param name="ip">Address of the client.</param>
  /// <returns>True, if the livestream is started, receives with Icecast and the credentials for sending match.</returns>
  public bool CanIngest(Guid id, string? user, string? password, string? ip)
  {
    using var lease = limiter.AttemptAcquire(Partition(ip));
    return lease.IsAcquired && repository.Exists(id) && repository.Load(id) is { Enabled: true, SourceType: LivestreamSourceType.IcecastPush }
      && CanPublish(new MediaMtxAuthRequest { User = user, Password = password, Ip = ip, Protocol = "icecast" }, id, true);
  }

  private static (bool Valid, Guid Id, bool Ingest) ParsePath(string path)
  {
    var ingest = path.StartsWith(LivestreamPaths.IngestPrefix, StringComparison.Ordinal);
    var prefix = ingest ? LivestreamPaths.IngestPrefix : LivestreamPaths.LivePrefix;
    if (!path.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(path[prefix.Length..], "D", out var id)
      || (ingest ? LivestreamPaths.Ingest(id) : LivestreamPaths.Live(id)) != path)
    {
      return (false, Guid.Empty, false);
    }

    return (true, id, ingest);
  }

  private bool CanPublish(MediaMtxAuthRequest request, Guid id, bool matchingType)
  {
    var password = string.IsNullOrEmpty(request.Token) ? request.Password : request.Token;
    var userMatches = string.IsNullOrEmpty(request.User) || request.User == LivestreamPushSecret.Username;
    var allowed = matchingType && userMatches && LivestreamPushSecret.Verify(password, repository.LoadPushSecretHash(id));
    if (!allowed && !string.IsNullOrEmpty(password))
    {
      logger.LogWarning("Sending to livestream {Id} from {Ip} with {Protocol} was rejected.", id, request.Ip, request.Protocol);
    }

    return allowed;
  }

  private async Task<(string ClientId, bool Admin, IReadOnlyCollection<Guid> Groups)?> CanRead(MediaMtxAuthRequest request, Guid id, CancellationToken cancellationToken)
  {
    var token = string.IsNullOrEmpty(request.Token) ? request.Password : request.Token;
    if (string.IsNullOrEmpty(token) || await tokenValidator.Validate(token, cancellationToken).ConfigureAwait(false) is not { } user)
    {
      return null;
    }

    var clientId = user.GetClaim(OpenIddictConstants.Claims.Subject);
    if (string.IsNullOrEmpty(clientId))
    {
      return null;
    }

    if ((user.GetClaim(OpenIddictConstants.Claims.Role) ?? string.Empty).Contains(Roles.Admin, StringComparison.Ordinal))
    {
      return long.TryParse(clientId, out var userId) && (await authClient.GetAdminPermissions(userId, user.GetAuthorizationId()).ConfigureAwait(false))?.HasAny(Permissions.Livestreams.View) == true
        ? (clientId, true, [])
        : null;
    }

    var groups = await authClient.GetGroups(clientId).ConfigureAwait(false) ?? [];
    return repository.IsInGroup(id, groups) ? (clientId, false, groups) : null;
  }
}
