using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Infrastructure.IO;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Receives livestreams from broadcast software, which sends like to an Icecast server with <c>PUT /livestream/ingest/{id}</c>, e.g. BUTT or Mixxx.
/// The audio is transcoded to Opus and sent to MediaMTX. Only one sender per livestream is accepted.
/// </summary>
public static class IcecastIngestEndpoint
{
  /// <summary>
  /// Path below which broadcast software sends.
  /// </summary>
  public const string PathPrefix = "/livestream/ingest/";

  private static readonly ConcurrentDictionary<Guid, bool> Active = new();

  /// <summary>
  /// Handles one sender until it stops sending.
  /// </summary>
  /// <param name="context">The request of the sender.</param>
  public static async Task Handle(HttpContext context)
  {
    var services = context.RequestServices;
    var path = context.Request.Path.Value ?? string.Empty;
    if (!Guid.TryParseExact(path[Math.Min(PathPrefix.Length, path.Length)..], "D", out var id))
    {
      context.Response.StatusCode = StatusCodes.Status404NotFound;
      return;
    }

    if (context.Request.Method != HttpMethods.Put)
    {
      context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
      context.Response.Headers.Allow = HttpMethods.Put;
      return;
    }

    var (user, password) = BasicCredentials(context.Request.Headers.Authorization);
    if (!services.GetRequiredService<MediaMtxAuthorizer>().CanIngest(id, user, password, context.Connection.RemoteIpAddress?.ToString()))
    {
      context.Response.StatusCode = StatusCodes.Status401Unauthorized;
      context.Response.Headers.WWWAuthenticate = "Basic realm=\"My Media Lib\"";
      return;
    }

    if (!Active.TryAdd(id, true))
    {
      context.Response.StatusCode = StatusCodes.Status409Conflict;
      return;
    }

    try
    {
      if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } maxSize)
      {
        maxSize.MaxRequestBodySize = null;
      }

      var settings = services.GetRequiredService<ILivestreamRepository>().Load(id);
      var factory = services.GetRequiredService<LivestreamPublisherFactory>();
      var internalPassword = services.GetRequiredService<MediaMtxCredentials>().PathPassword(LivestreamPaths.Live(id));
      string[] format = InputFormat(context.Request.ContentType) is { } name ? ["-f", name] : [];
      var exit = await FfmpegProcess.Run(
        [.. FfmpegProcess.ProgressArguments, .. format, .. LivestreamPublisherFactory.PipeInput, .. factory.Output(settings, "aresample=async=1", 2)],
        (stdin, token) => context.Request.Body.CopyToAsync(stdin, token),
        null,
        line => line.Replace(internalPassword, "***", StringComparison.Ordinal),
        LivestreamPublisher.Watchdog,
        context.RequestAborted).ConfigureAwait(false);
      var logger = services.GetRequiredService<ILogger<LivestreamPublisher>>();
      if (logger.IsEnabled(LogLevel.Information))
      {
        logger.LogInformation("Sending to livestream {Id} with Icecast ended (no data: {Stalled}, exit code: {ExitCode}).", id, exit.Stalled, exit.ExitCode);
      }
    }
    finally
    {
      Active.TryRemove(id, out _);
    }
  }

  private static (string? User, string? Password) BasicCredentials(string? header)
  {
    if (!AuthenticationHeaderValue.TryParse(header, out var value) || !string.Equals(value.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) || value.Parameter == null)
    {
      return (null, null);
    }

    try
    {
      var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(value.Parameter));
      var separator = decoded.IndexOf(':');
      return separator < 0 ? (decoded, null) : (decoded[..separator], decoded[(separator + 1)..]);
    }
    catch (FormatException)
    {
      return (null, null);
    }
  }

  private static string? InputFormat(string? contentType) => contentType?.Split(';')[0].Trim().ToLowerInvariant() switch
  {
    "audio/mpeg" or "audio/mp3" => "mp3",
    "audio/aac" or "audio/aacp" => "aac",
    "audio/ogg" or "application/ogg" => "ogg",
    "audio/webm" or "video/webm" => "webm",
    _ => null,
  };
}
