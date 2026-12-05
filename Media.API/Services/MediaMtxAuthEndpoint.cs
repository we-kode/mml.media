using Media.Application.Models;
using Media.Application.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

namespace Media.API.Services;

/// <summary>
/// Answers the authentication requests of MediaMTX on the internal hook port. Only <c>POST /internal/mediamtx/auth</c> from an address of MediaMTX is answered.
/// </summary>
public static class MediaMtxAuthEndpoint
{
  /// <summary>
  /// Path of the authentication requests.
  /// </summary>
  public const string Path = "/internal/mediamtx/auth";

  private const int MaxRequestSize = 16 * 1024;
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
  private static readonly TimeSpan AddressCacheDuration = TimeSpan.FromSeconds(30);
  private static AddressCache mediaMtxAddresses = new(string.Empty, [], DateTimeOffset.MinValue);

  private sealed record AddressCache(string Host, IPAddress[] Addresses, DateTimeOffset Expires);

  /// <summary>
  /// Handles one request on the hook port.
  /// </summary>
  /// <param name="context">The request.</param>
  public static async Task Handle(HttpContext context)
  {
    if (context.Request.Method != HttpMethods.Post || context.Request.Path != Path)
    {
      context.Response.StatusCode = StatusCodes.Status404NotFound;
      return;
    }

    var services = context.RequestServices;
    var options = services.GetRequiredService<MediaMtxOptions>();
    if (!await FromMediaMtx(context.Connection.RemoteIpAddress, options.Host).ConfigureAwait(false))
    {
      services.GetRequiredService<ILogger<MediaMtxAuthorizer>>().LogWarning("Authentication request from {Ip}, which is not MediaMTX, was rejected.", context.Connection.RemoteIpAddress);
      context.Response.StatusCode = StatusCodes.Status403Forbidden;
      return;
    }

    MediaMtxAuthRequest? request;
    try
    {
      if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
      {
        limit.MaxRequestBodySize = MaxRequestSize;
      }

      request = await JsonSerializer.DeserializeAsync<MediaMtxAuthRequest>(context.Request.Body, Json, context.RequestAborted).ConfigureAwait(false);
    }
    catch (Exception e) when (e is JsonException or BadHttpRequestException)
    {
      request = null;
    }

    var (allowed, expireAt) = request == null
      ? (false, null)
      : await services.GetRequiredService<MediaMtxAuthorizer>().Authorize(request, context.RequestAborted).ConfigureAwait(false);
    if (!allowed)
    {
      context.Response.StatusCode = StatusCodes.Status401Unauthorized;
      return;
    }

    context.Response.StatusCode = StatusCodes.Status200OK;
    if (expireAt.HasValue)
    {
      await context.Response.WriteAsJsonAsync(new { expireAt = expireAt.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ") }, context.RequestAborted).ConfigureAwait(false);
    }
  }

  private static async Task<bool> FromMediaMtx(IPAddress? remote, string host)
  {
    if (remote == null)
    {
      return false;
    }

    var address = remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote;
    var cached = mediaMtxAddresses;
    if (cached.Host != host || DateTimeOffset.UtcNow >= cached.Expires || !cached.Addresses.Contains(address))
    {
      try
      {
        var addresses = (await Dns.GetHostAddressesAsync(host).ConfigureAwait(false)).Select(a => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToArray();
        mediaMtxAddresses = cached = new AddressCache(host, addresses, DateTimeOffset.UtcNow.Add(AddressCacheDuration));
      }
      catch (SocketException)
      {
        return false;
      }
    }

    return cached.Addresses.Contains(address);
  }
}
