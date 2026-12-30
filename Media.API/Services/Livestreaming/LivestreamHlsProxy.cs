using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Lets ffmpeg read HLS sources with credentials, which ffmpeg can not send itself. ffmpeg requests playlists and segments from this proxy on the
/// loopback port, the proxy requests them from the source and rewrites the urls in playlists to itself. Credentials are only sent to the host of the source.
/// </summary>
public partial class LivestreamHlsProxy(int port)
{
  private const int MaxPlaylistSize = 1024 * 1024;
  private readonly ConcurrentDictionary<string, (LivestreamSource Source, LivestreamSecret Secret)> sessions = new();

  /// <summary>
  /// Port of the proxy on the loopback address.
  /// </summary>
  public int Port => port;

  /// <summary>
  /// Opens a session for one source.
  /// </summary>
  /// <param name="source">The settings of the source.</param>
  /// <param name="secret">The credentials of the source.</param>
  /// <returns>The address of the playlist of the source at the proxy and the id of the session.</returns>
  public (string Url, string Session) Open(LivestreamSource source, LivestreamSecret secret)
  {
    var session = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    sessions[session] = (source, secret);
    return (ProxyUrl(session, new Uri(source.Url!)), session);
  }

  /// <summary>
  /// Closes a session. Further requests of the session are rejected.
  /// </summary>
  /// <param name="session">The id of the session.</param>
  public void Close(string session) => sessions.TryRemove(session, out _);

  /// <summary>
  /// Answers a request of ffmpeg on the proxy port.
  /// </summary>
  /// <param name="context">The request.</param>
  public async Task Handle(HttpContext context)
  {
    var parts = context.Request.Path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries) ?? [];
    if (context.Request.Method != HttpMethods.Get || context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote)
      || parts.Length < 3 || parts[0] != "hls" || !sessions.TryGetValue(parts[1], out var entry) || Decode(parts[2]) is not { } target)
    {
      context.Response.StatusCode = StatusCodes.Status404NotFound;
      return;
    }

    try
    {
      using var response = await context.RequestServices.GetRequiredService<LivestreamSourceClient>()
        .Get(target, entry.Source, entry.Secret, context.RequestAborted).ConfigureAwait(false);
      var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
      context.Response.ContentType = mediaType.Length > 0 ? mediaType : "application/octet-stream";
      await using var body = await response.Content.ReadAsStreamAsync(context.RequestAborted).ConfigureAwait(false);
      if (mediaType.Contains("mpegurl", StringComparison.OrdinalIgnoreCase) || target.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
      {
        var playlist = await ReadLimited(body).ConfigureAwait(false);
        await context.Response.WriteAsync(Rewrite(playlist, response.RequestMessage?.Options.TryGetValue(LivestreamSourceClient.RequestedUrl, out var answered) == true ? answered : target, parts[1]), context.RequestAborted).ConfigureAwait(false);
        return;
      }

      await body.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
    }
    catch (Exception e) when (e is HttpRequestException or UnauthorizedAccessException or InvalidDataException or TaskCanceledException)
    {
      if (!context.Response.HasStarted)
      {
        context.Response.StatusCode = e is UnauthorizedAccessException ? StatusCodes.Status403Forbidden : StatusCodes.Status502BadGateway;
      }
    }
  }

  /// <summary>
  /// Replaces all urls of a playlist by urls of the proxy.
  /// </summary>
  /// <param name="playlist">The playlist.</param>
  /// <param name="playlistUrl">The url of the playlist at the source, against which relative urls are resolved.</param>
  /// <param name="session">The id of the session.</param>
  /// <returns>The rewritten playlist.</returns>
  internal string Rewrite(string playlist, Uri playlistUrl, string session)
  {
    var lines = playlist.Replace("\r\n", "\n").Split('\n').Select(line =>
    {
      var trimmed = line.Trim();
      if (trimmed.Length == 0)
      {
        return line;
      }

      return trimmed.StartsWith('#')
        ? UriAttribute().Replace(line, match => $"URI=\"{Proxy(match.Groups["uri"].Value)}\"")
        : Proxy(trimmed);
    });
    return string.Join('\n', lines);

    string Proxy(string uri) => Uri.TryCreate(playlistUrl, uri, out var absolute) ? ProxyUrl(session, absolute) : uri;
  }

  private string ProxyUrl(string session, Uri target)
  {
    var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(target.AbsoluteUri)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    var name = Path.GetFileName(target.AbsolutePath);
    return $"http://127.0.0.1:{port}/hls/{session}/{encoded}/{(name.Length > 0 ? Uri.EscapeDataString(name) : "index")}";
  }

  private static Uri? Decode(string encoded)
  {
    try
    {
      var base64 = encoded.Replace('-', '+').Replace('_', '/');
      base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
      return Uri.TryCreate(Encoding.UTF8.GetString(Convert.FromBase64String(base64)), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null;
    }
    catch (FormatException)
    {
      return null;
    }
  }

  private static async Task<string> ReadLimited(Stream body)
  {
    var buffer = new MemoryStream();
    var chunk = new byte[16 * 1024];
    int read;
    while ((read = await body.ReadAsync(chunk).ConfigureAwait(false)) > 0)
    {
      await buffer.WriteAsync(chunk.AsMemory(0, read)).ConfigureAwait(false);
      if (buffer.Length > MaxPlaylistSize)
      {
        throw new InvalidDataException("The playlist is too large.");
      }
    }

    return Encoding.UTF8.GetString(buffer.ToArray());
  }

  [GeneratedRegex(@"URI=""(?<uri>[^""]+)""")]
  private static partial Regex UriAttribute();
}
