using Media.Application.Contracts.IO;
using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Reads and converts audio files with ffprobe and ffmpeg.
/// </summary>
public class AudioConverter : IAudioConverter
{
  // conversions at the same time, so many uploads do not use all cores
  private const int Parallel = 2;

  // highest bitrate of MP3 files in kbit/s
  private const int MaxBitrate = 320;

  private static readonly SemaphoreSlim slots = new(Parallel);

  // time without output, after which a hanging process is stopped
  private static readonly TimeSpan Watchdog = TimeSpan.FromMinutes(1);

  // uploaded files must neither open other files or urls nor select another demuxer
  private static readonly string[] Restrictions = ["-protocol_whitelist", "file", "-format_whitelist", "mp3,mov,flac,ogg,wav,aiff"];

  public async Task<AudioProbe?> Probe(string path, CancellationToken cancellationToken)
  {
    using var json = new MemoryStream();
    var exit = await FfmpegProcess.Run(
      ["-hide_banner", "-loglevel", "error", .. Restrictions, "-select_streams", "a:0",
        "-show_entries", "format=duration,bit_rate:format_tags:stream=codec_name,duration,bit_rate:stream_tags", "-of", "json", path],
      input: null,
      output: (stream, token) => stream.CopyToAsync(json, token),
      redact: line => line,
      watchdog: Watchdog,
      cancellationToken,
      "ffprobe").ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    return exit.ExitCode == 0 ? Parse(json.ToArray()) : null;
  }

  public async Task ToMp3(string inputPath, string outputPath, int bitrate, CancellationToken cancellationToken)
  {
    await slots.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      var exit = await FfmpegProcess.Run(
        [.. FfmpegProcess.ProgressArguments, .. Restrictions, "-y", "-i", inputPath, "-map", "0:a:0", "-map_metadata", "-1", "-map_chapters", "-1",
          "-c:a", "libmp3lame", "-b:a", string.Create(CultureInfo.InvariantCulture, $"{Math.Min(bitrate, MaxBitrate)}k"), "-f", "mp3", outputPath],
        input: null,
        output: null,
        redact: line => line,
        watchdog: Watchdog,
        cancellationToken).ConfigureAwait(false);
      cancellationToken.ThrowIfCancellationRequested();
      if (exit.ExitCode != 0)
      {
        throw new IOException($"The file could not be converted: {string.Join(" ", exit.LastLines.TakeLast(3))}");
      }
    }
    finally
    {
      slots.Release();
    }
  }

  private static AudioProbe? Parse(byte[] json)
  {
    using var document = JsonDocument.Parse(json);
    var root = document.RootElement;
    if (!root.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0 || !root.TryGetProperty("format", out var format))
    {
      return null;
    }

    var stream = streams[0];
    var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    // Ogg files have the tags at the stream, all others at the file
    foreach (var element in new[] { format, stream })
    {
      if (element.TryGetProperty("tags", out var values))
      {
        foreach (var tag in values.EnumerateObject())
        {
          tags.TryAdd(tag.Name, tag.Value.ToString());
        }
      }
    }

    var duration = Number(format, "duration") ?? Number(stream, "duration") ?? 0;
    return new AudioProbe(
      stream.TryGetProperty("codec_name", out var codec) ? codec.ToString() : string.Empty,
      TimeSpan.FromSeconds(duration),
      (int)Math.Round((Number(stream, "bit_rate") ?? Number(format, "bit_rate") ?? 0) / 1000),
      tags);
  }

  private static double? Number(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) && double.TryParse(value.ToString(), CultureInfo.InvariantCulture, out var number) ? number : null;
}
