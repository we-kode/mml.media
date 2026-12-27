using Media.Application.Contracts.IO;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Splits audio files with ffmpeg into short mono MP3 parts for the transcription.
/// </summary>
public class AudioSegmenter : IAudioSegmenter
{
  /// <summary>Maximum length of a part in seconds. Whisper models listen to 30 seconds at once.</summary>
  public const double PartSeconds = 30;

  /// <summary>Seconds before the maximum end of a part, in which the quietest moment is searched to cut at.</summary>
  public const double QuietWindow = 8;

  /// <summary>Length of a measured loudness in seconds.</summary>
  public const double LoudnessStep = 0.1;

  private const int LoudnessRate = 8000;

  /// <summary>Time after which a hanging ffmpeg is stopped, so the following jobs are not blocked.</summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

  private const string Executable = "ffmpeg";

  public async Task<IList<(string Path, double Start, double End)>> Split(string inputPath, string folder, CancellationToken cancellationToken)
  {
    var raw = Path.Combine(folder, $"loudness_{Guid.NewGuid():N}.raw");
    await Run(["-hide_banner", "-nostdin", "-y", "-i", inputPath, "-vn", "-ac", "1", "-ar", LoudnessRate.ToString(CultureInfo.InvariantCulture), "-f", "s16le", raw], cancellationToken).ConfigureAwait(false);
    var cuts = PlanCuts(Loudness(raw));
    File.Delete(raw);

    // one run of ffmpeg writes all parts, so long recordings are decoded only once
    var pattern = $"part_{Guid.NewGuid():N}_";
    var times = string.Join(',', cuts.Skip(1).Select(cut => Seconds(cut.Start)));
    await Run(["-hide_banner", "-nostdin", "-y", "-i", inputPath, "-vn", "-ac", "1", "-ar", "16000", "-b:a", "48k", "-f", "segment",
      .. times.Length == 0 ? new[] { "-segment_time", Seconds(cuts[0].End + 1) } : ["-segment_times", times],
      "-reset_timestamps", "1", "-segment_format", "mp3", Path.Combine(folder, $"{pattern}%05d.mp3")], cancellationToken).ConfigureAwait(false);
    var files = Directory.GetFiles(folder, $"{pattern}*.mp3").Order(StringComparer.Ordinal).ToList();
    if (files.Count != cuts.Count)
    {
      throw new InvalidOperationException($"ffmpeg wrote {files.Count} instead of {cuts.Count} parts.");
    }

    return [.. files.Zip(cuts, (path, cut) => (path, cut.Start, cut.End))];
  }

  /// <summary>
  /// Returns the parts of an audio: each ends at the quietest moment within the window before its maximum end.
  /// </summary>
  /// <param name="loudness">The loudness of each step of the audio.</param>
  /// <returns>Start and end of each part in seconds.</returns>
  public static IList<(double Start, double End)> PlanCuts(IReadOnlyList<double> loudness)
  {
    const int maximum = (int)(PartSeconds / LoudnessStep);
    const int window = (int)(QuietWindow / LoudnessStep);
    var parts = new List<(double Start, double End)>();
    var start = 0;
    while (loudness.Count - start > maximum)
    {
      // the neighbours count as well, so a pause is preferred to a short drop
      var end = Enumerable.Range(start + maximum - window, window)
        .MinBy(step => loudness[step - 1] + loudness[step] + loudness[Math.Min(step + 1, loudness.Count - 1)]);
      parts.Add((start * LoudnessStep, end * LoudnessStep));
      start = end;
    }

    parts.Add((start * LoudnessStep, loudness.Count * LoudnessStep));
    return parts;
  }

  // reads the samples step by step, because those of long recordings are large
  private static List<double> Loudness(string path)
  {
    var loudness = new List<double>();
    var buffer = new byte[(int)(LoudnessRate * LoudnessStep) * sizeof(short)];
    using var file = File.OpenRead(path);
    for (int read; (read = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) >= sizeof(short);)
    {
      var sum = 0d;
      foreach (var value in MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, read / sizeof(short) * sizeof(short))))
      {
        sum += (double)value * value;
      }

      loudness.Add(sum / (read / sizeof(short)));
    }

    return loudness;
  }

  public async Task<string> Cut(string inputPath, string folder, double start, double seconds, CancellationToken cancellationToken)
  {
    var path = Path.Combine(folder, $"segment_{Guid.NewGuid():N}.mp3");
    await Run(["-hide_banner", "-nostdin", "-y", "-ss", Seconds(start), "-t", Seconds(seconds), "-i", inputPath,
      "-vn", "-ac", "1", "-ar", "16000", "-b:a", "48k", "-f", "mp3", path], cancellationToken).ConfigureAwait(false);
    return path;
  }

  private static string Seconds(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

  private static async Task<string> Run(IEnumerable<string> arguments, CancellationToken cancellationToken)
  {
    var start = new ProcessStartInfo(Executable)
    {
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true,
    };
    foreach (var argument in arguments)
    {
      start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("ffmpeg could not be started.");
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(Timeout);
    try
    {
      var output = await process.StandardError.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
      await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
      if (process.ExitCode != 0)
      {
        throw new InvalidOperationException($"ffmpeg failed with exit code {process.ExitCode}: {string.Join(' ', output.Split('\n').TakeLast(3)).Trim()}");
      }

      return output;
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
      throw new TimeoutException($"ffmpeg did not finish within {Timeout.TotalMinutes} minutes.");
    }
    finally
    {
      if (!process.HasExited)
      {
        process.Kill(entireProcessTree: true);
      }
    }
  }
}
