using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Builds how ffmpeg sends a livestream, whose source Media connects itself, to MediaMTX: sound cards, internet radio, Icecast, HLS
/// and encoders sending to MML, whose audio is transcoded to Opus. Credentials of sources never appear in the arguments of ffmpeg.
/// </summary>
public class LivestreamPublisherFactory(
  ILivestreamRepository repository,
  ILivestreamSecretProtector protector,
  LivestreamSourceValidator validator,
  LivestreamHlsProxy hlsProxy,
  MediaMtxCredentials credentials,
  MediaMtxOptions options,
  IServiceProvider services,
  ILogger<LivestreamPublisherFactory> logger)
{
  /// <summary>
  /// Returns whether Media itself sends the livestream to MediaMTX.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <returns>True for sound cards, internet radio and encoders, whose audio is transcoded.</returns>
  public static bool HasPublisher(LivestreamSourceType type) =>
    type.IsLocal() || type is LivestreamSourceType.HttpPull or LivestreamSourceType.RtspSrtRtmpPush;

  /// <summary>
  /// Builds the publisher of a livestream. Hosts of internet radio sources are checked again before every connection.
  /// </summary>
  /// <param name="livestream">The livestream.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>The plan or null, if the source can not be used.</returns>
  public async Task<PublisherPlan?> Create(LivestreamSettings livestream, CancellationToken cancellationToken = default)
  {
    var source = livestream.Source;
    var secret = LoadSecret(livestream);
    if (secret == null)
    {
      return null;
    }

    var path = LivestreamPaths.Live(livestream.RecordId);
    string Redact(string line) => LivestreamSourceExtensions.Redact(line, secret).Replace(credentials.PathPassword(path), "***", StringComparison.Ordinal);
    switch (livestream.SourceType)
    {
      case LivestreamSourceType.LocalInput or LivestreamSourceType.VirtualInput:
        var inputs = source.Inputs ?? [1];
        // the sound card provides smoothed timestamps, timestamps of the arrival would jitter and let the resampler distort the audio
        string[] capture = ["-f", livestream.SourceType == LivestreamSourceType.LocalInput ? "alsa" : "pulse", "-thread_queue_size", "64",
          "-fflags", "nobuffer", "-flags", "low_delay", "-i", source.Device ?? string.Empty];
        var pan = inputs.Count == 1 ? $"pan=mono|c0=c{inputs[0] - 1}" : $"pan=stereo|c0=c{inputs[0] - 1}|c1=c{inputs[1] - 1}";
        return new PublisherPlan([.. FfmpegProcess.ProgressArguments, .. capture, .. Output(livestream, $"{pan},aresample=async=1", inputs.Count)], null, Redact);

      case LivestreamSourceType.HttpPull:
        if (!Uri.TryCreate(source.Url, UriKind.Absolute, out var url) || await validator.ResolveAllowed(url.IdnHost, cancellationToken).ConfigureAwait(false) == null)
        {
          logger.LogWarning("The source of livestream {Id} is not reachable or not allowed.", livestream.RecordId);
          return null;
        }

        if (url.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
          var (playlist, session) = hlsProxy.Open(source, secret);
          return new PublisherPlan([.. FfmpegProcess.ProgressArguments, .. Paced, "-f", "hls", "-i", playlist, .. Output(livestream, "aresample=async=1", 2)],
            null, Redact, () => hlsProxy.Close(session));
        }

        return new PublisherPlan([.. FfmpegProcess.ProgressArguments, .. PipeInput, .. Output(livestream, "aresample=async=1", 2)],
          (stdin, token) => CopySource(url, source, secret, stdin, token), Redact);

      case LivestreamSourceType.RtspSrtRtmpPush:
        var ingest = LivestreamPaths.Ingest(livestream.RecordId);
        return new PublisherPlan(
          [.. FfmpegProcess.ProgressArguments, "-rtsp_transport", "tcp", "-fflags", "nobuffer", "-i", InternalUrl(ingest), .. Output(livestream, "aresample=async=1", 2)],
          null,
          line => Redact(line).Replace(credentials.PathPassword(ingest), "***", StringComparison.Ordinal));

      default:
        return null;
    }
  }

  /// <summary>
  /// Input arguments, which read a source at its own speed. Sources over http arrive in blocks of up to several seconds, which would otherwise be
  /// encoded and sent at once, so the jitter buffers of the listeners would speed up the audio audibly.
  /// </summary>
  public static readonly string[] Paced = ["-readrate", "1"];

  /// <summary>
  /// Arguments of a source, which ffmpeg reads from its standard input at its own speed. The format is detected with the defaults of ffmpeg,
  /// a shorter detection lowers the quality.
  /// </summary>
  public static readonly string[] PipeInput = [.. Paced, "-fflags", "nobuffer", "-i", "pipe:0"];

  /// <summary>
  /// Returns the arguments, which encode the audio to Opus with 10 ms frames, keep the video and send both to the path of the livestream.
  /// </summary>
  /// <param name="livestream">The livestream.</param>
  /// <param name="filter">Audio filter.</param>
  /// <param name="channels">1 for mono, 2 for stereo.</param>
  /// <returns>The output arguments of ffmpeg.</returns>
  public string[] Output(LivestreamSettings livestream, string filter, int channels)
  {
    string[] video = livestream.Kind == LivestreamKind.Video ? ["-map", "0:v:0?", "-c:v", "copy"] : ["-vn"];
    return
    [
      "-map", "0:a:0", .. video, "-af", filter,
      "-c:a", "libopus", "-b:a", channels == 1 ? "64k" : "128k", "-application", "lowdelay", "-frame_duration", "10", "-ar", "48000", "-ac", channels.ToString(),
      "-f", "rtsp", "-rtsp_transport", "tcp", InternalUrl(LivestreamPaths.Live(livestream.RecordId)),
    ];
  }

  private string InternalUrl(string path) => credentials.InternalUrl(options.RtspUrl, path);

  private LivestreamSecret? LoadSecret(LivestreamSettings livestream)
  {
    var protectedSecret = livestream.HasSecret ? repository.LoadProtectedSecret(livestream.RecordId) : null;
    if (protectedSecret == null)
    {
      return new LivestreamSecret();
    }

    var secret = protector.Unprotect(protectedSecret);
    if (secret == null)
    {
      logger.LogWarning("The credentials of livestream {Id} can not be decrypted. Enter them again.", livestream.RecordId);
    }

    return secret;
  }

  private async Task CopySource(Uri url, LivestreamSource source, LivestreamSecret secret, Stream stdin, CancellationToken cancellationToken)
  {
    using var response = await services.GetRequiredService<LivestreamSourceClient>().Get(url, source, secret, cancellationToken).ConfigureAwait(false);
    await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
    await body.CopyToAsync(stdin, cancellationToken).ConfigureAwait(false);
  }
}
