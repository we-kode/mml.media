using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Checks within 10 seconds, whether the source of a livestream can be reached with its credentials and sends a supported format.
/// </summary>
public class LivestreamSourceTester(IServiceProvider services, IAudioDevices audioDevices, LivestreamSourceValidator validator)
{
  /// <summary>
  /// Longest duration of a test.
  /// </summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

  /// <summary>
  /// Tests a source.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <param name="source">The settings of the source.</param>
  /// <param name="secret">The credentials of the source.</param>
  /// <param name="cancellationToken">Cancels the test.</param>
  /// <returns>The result, whose code is null, if the source works, otherwise an error code of <see cref="LivestreamErrors"/> with its reason.</returns>
  public async Task<LivestreamTestResult> Test(LivestreamSourceType type, LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken = default)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(Timeout);
    try
    {
      return type switch
      {
        LivestreamSourceType.LocalInput => audioDevices.List().Any(d => d.Device == source.Device) ? LivestreamTestResult.Ok : new(LivestreamErrors.UnknownDevice),
        LivestreamSourceType.VirtualInput => (await audioDevices.ListVirtual(timeout.Token).ConfigureAwait(false)).Any(d => d.Device == source.Device)
          ? LivestreamTestResult.Ok : new(LivestreamErrors.UnknownDevice),
        LivestreamSourceType.HttpPull => await TestHttp(source, secret, timeout.Token).ConfigureAwait(false),
        LivestreamSourceType.WebRtcPull => await TestWhep(source, secret, timeout.Token).ConfigureAwait(false),
        LivestreamSourceType.ChannelServer => await TestChannel(source, secret, timeout.Token).ConfigureAwait(false),
        LivestreamSourceType.RtspSrtPull when source.Url?.StartsWith("rtsp", StringComparison.OrdinalIgnoreCase) == true => await TestTcp(new Uri(source.Url), timeout.Token).ConfigureAwait(false),
        _ => new(LivestreamErrors.NotTestable),
      };
    }
    catch (UnauthorizedAccessException)
    {
      return new(LivestreamErrors.SourceUnauthorized);
    }
    catch (Exception e) when (e is HttpRequestException or SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
    {
      return Unreachable(e);
    }
  }

  private async Task<LivestreamTestResult> TestChannel(LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    var client = services.GetRequiredService<IChannelServerClient>();
    for (var skip = 0; ; skip += List.Take)
    {
      var (channels, error) = await client.List(source.Url!, secret.Token, null, skip, List.Take, cancellationToken).ConfigureAwait(false);
      if (error != null)
      {
        return new(error);
      }

      var channel = channels!.Items.FirstOrDefault(c => c.Id == source.Channel);
      if (channel != null)
      {
        return channel.Live ? LivestreamTestResult.Ok : new(null, LivestreamTestReasons.ChannelNotLive);
      }

      if (channels.Items.Count == 0 || skip + channels.Items.Count >= channels.TotalCount)
      {
        return new(LivestreamErrors.UnknownChannel);
      }
    }
  }

  // the handler wraps the errors of the connection, so the reason is searched in the inner exceptions
  private static LivestreamTestResult Unreachable(Exception error)
  {
    for (var e = error; e != null; e = e.InnerException)
    {
      var reason = e switch
      {
        SourceRequestException request => request.Reason,
        HttpRequestException { StatusCode: not null } => null,
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => LivestreamTestReasons.HostNotFound,
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } or AuthenticationException => LivestreamTestReasons.TlsFailed,
        SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => LivestreamTestReasons.HostNotFound,
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => LivestreamTestReasons.ConnectionRefused,
        SocketException { SocketErrorCode: SocketError.TimedOut } or OperationCanceledException or TimeoutException => LivestreamTestReasons.Timeout,
        SocketException => LivestreamTestReasons.HostUnreachable,
        _ => null,
      };
      if (e is HttpRequestException { StatusCode: { } code })
      {
        return new(LivestreamErrors.SourceUnreachable, LivestreamTestReasons.HttpError, (int)code);
      }

      if (reason != null)
      {
        return new(LivestreamErrors.SourceUnreachable, reason);
      }
    }

    return new(LivestreamErrors.SourceUnreachable);
  }

  private async Task<LivestreamTestResult> TestHttp(LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    var url = new Uri(source.Url!);
    using var response = await services.GetRequiredService<LivestreamSourceClient>().Get(url, source, secret, cancellationToken).ConfigureAwait(false);
    var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
    await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
    var start = new byte[16];
    var read = await body.ReadAtLeastAsync(start, start.Length, false, cancellationToken).ConfigureAwait(false);
    // the content type comes from the source, so it is shortened before it is returned
    var contentType = mediaType.Length == 0 ? null : mediaType[..Math.Min(mediaType.Length, 100)];
    if (read == 0)
    {
      return new(LivestreamErrors.InvalidResponse, LivestreamTestReasons.EmptyResponse);
    }

    if (url.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) || mediaType.Contains("mpegurl", StringComparison.OrdinalIgnoreCase))
    {
      return Encoding.UTF8.GetString(start, 0, read).TrimStart('﻿').StartsWith("#EXTM3U", StringComparison.Ordinal)
        ? LivestreamTestResult.Ok
        : new(LivestreamErrors.InvalidResponse, LivestreamTestReasons.NotAPlaylist, ContentType: contentType);
    }

    var supported = mediaType.Length == 0 || mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || mediaType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
      || mediaType is "application/ogg" or "application/octet-stream";
    return supported ? LivestreamTestResult.Ok : new(LivestreamErrors.InvalidResponse, LivestreamTestReasons.UnsupportedFormat, ContentType: contentType);
  }

  private async Task<LivestreamTestResult> TestWhep(LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    try
    {
      using var response = await services.GetRequiredService<LivestreamSourceClient>().Get(new Uri(source.Url!), source, secret, cancellationToken).ConfigureAwait(false);
      return LivestreamTestResult.Ok;
    }
    catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.BadRequest or HttpStatusCode.UnsupportedMediaType)
    {
      // a WHEP endpoint only accepts offers, but answers
      return LivestreamTestResult.Ok;
    }
    catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound)
    {
      return new(LivestreamErrors.InvalidResponse, LivestreamTestReasons.HttpError, (int)HttpStatusCode.NotFound);
    }
  }

  private async Task<LivestreamTestResult> TestTcp(Uri url, CancellationToken cancellationToken)
  {
    if (await validator.ResolveAllowed(url.IdnHost, cancellationToken).ConfigureAwait(false) is not { } address)
    {
      // a host, which can not be resolved, throws and is told apart from a forbidden one
      await Dns.GetHostAddressesAsync(url.IdnHost, cancellationToken).ConfigureAwait(false);
      return new(LivestreamErrors.SourceUnreachable, LivestreamTestReasons.ForbiddenTarget);
    }

    using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
    await socket.ConnectAsync(address, url.IsDefaultPort || url.Port < 0 ? (url.Scheme == "rtsps" ? 322 : 554) : url.Port, cancellationToken).ConfigureAwait(false);
    return LivestreamTestResult.Ok;
  }
}
