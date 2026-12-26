using Media.Application.Contracts.IO;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Splits audio files with ffmpeg into mono MP3 segments, which stay far below the upload limit of 25 MB of the transcription APIs.
/// </summary>
public partial class AudioSegmenter : IAudioSegmenter
{
  /// <summary>Target length of a segment in seconds.</summary>
  public const double SegmentSeconds = 600;

  /// <summary>Seconds before the target end of a segment, in which a silence is searched to cut at.</summary>
  public const double SilenceWindow = 90;

  /// <summary>Seconds a segment overlaps the previous one, if it is not cut at a silence.</summary>
  public const double Overlap = 3;

  /// <summary>Time after which a hanging ffmpeg is stopped, so the following jobs are not blocked.</summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

  private const string Executable = "ffmpeg";

  public async Task<IList<(string Path, double Start, bool Overlaps)>> Split(string inputPath, string folder, CancellationToken cancellationToken)
  {
    var analysis = await Run(["-hide_banner", "-nostdin", "-i", inputPath, "-af", "silencedetect=noise=-35dB:d=0.4", "-f", "null", "-"], cancellationToken).ConfigureAwait(false);
    var duration = Duration().Match(analysis) is { Success: true } match
      ? TimeSpan.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture).TotalSeconds
      : throw new InvalidOperationException("The duration of the audio could not be determined.");
    var silences = SilenceEnd().Matches(analysis)
      .Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - (double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 2))
      .ToList();

    var segments = new List<(string Path, double Start, bool Overlaps)>();
    foreach (var (start, end, overlaps) in PlanCuts(duration, silences))
    {
      var path = Path.Combine(folder, $"segment_{segments.Count:D4}.mp3");
      await Run(["-hide_banner", "-nostdin", "-y", "-ss", Seconds(start), "-t", Seconds(end - start), "-i", inputPath,
        "-vn", "-ac", "1", "-ar", "16000", "-b:a", "48k", "-f", "mp3", path], cancellationToken).ConfigureAwait(false);
      segments.Add((path, start, overlaps));
    }

    return segments;
  }

  /// <summary>
  /// Returns the segments of an audio: each ends at the latest silence within the window before its target end, or at the target end overlapping the next segment.
  /// The last segment may be longer than the target length by up to the window.
  /// </summary>
  /// <param name="duration">Duration of the audio in seconds.</param>
  /// <param name="silences">Middles of the silences in seconds.</param>
  /// <returns>Start and end of each segment and whether it overlaps the previous one.</returns>
  public static IList<(double Start, double End, bool Overlaps)> PlanCuts(double duration, IList<double> silences)
  {
    var segments = new List<(double Start, double End, bool Overlaps)>();
    var start = 0.0;
    var overlaps = false;
    while (duration - start > SegmentSeconds + SilenceWindow)
    {
      var target = start + SegmentSeconds;
      var silence = silences.Where(s => s > target - SilenceWindow && s <= target).DefaultIfEmpty(double.NaN).Max();
      if (!double.IsNaN(silence))
      {
        segments.Add((start, silence, overlaps));
        start = silence;
        overlaps = false;
      }
      else
      {
        segments.Add((start, target, overlaps));
        start = target - Overlap;
        overlaps = true;
      }
    }

    segments.Add((start, duration, overlaps));
    return segments;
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

  [GeneratedRegex(@"Duration:\s*(\d+:\d{2}:\d{2}(?:\.\d+)?)")]
  private static partial Regex Duration();

  [GeneratedRegex(@"silence_end:\s*([\d\.]+)\s*\|\s*silence_duration:\s*([\d\.]+)")]
  private static partial Regex SilenceEnd();
}
