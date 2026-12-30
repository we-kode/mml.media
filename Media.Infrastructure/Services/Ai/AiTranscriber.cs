using Media.Application.Contracts.IO;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Transcribes singing and speech in short parts, which do not know each other. Transcription models pass the text of a part on to the next one;
/// with music they get stuck there, repeat the same words or a wrong language until the end.
/// </summary>
/// <param name="client">Calls the transcription API.</param>
/// <param name="segmenter">Splits the audio.</param>
/// <param name="delay">Waits before a rejected request is sent again, <see cref="Task.Delay(TimeSpan, CancellationToken)"/> if not set.</param>
public class AiTranscriber(IAiClient client, IAudioSegmenter segmenter, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
  /// <summary>
  /// Requests rejected in a row, because the provider limits their number, after which the transcription fails.
  /// </summary>
  public const int MaxRejections = 6;

  // a part is checked for skipped words from this length on, if it contains less words per second or a longer gap in seconds
  private const double MinCheckedSeconds = 12;
  private const double MinWordsPerSecond = 0.6;
  private const double MaxGap = 7;

  // shortest half of a part cut at a gap, additional words, from which on the halves replace the part, and their minimum certainty
  private const double MinHalf = 2;
  private const int MinSkippedWords = 4;
  private const double MinCertainty = -0.7;

  private static readonly double[] Temperatures = [0, 0.4, 0.8];

  /// <summary>
  /// Transcribes the audio. A part the model gets stuck in is transcribed again with more randomness. Without language, parts in another
  /// language than most of the text are transcribed again in the main language and the more certain text is kept.
  /// </summary>
  /// <param name="endpoint">The transcription API.</param>
  /// <param name="language">The language or null to detect it.</param>
  /// <param name="path">Path of the audio.</param>
  /// <param name="folder">Folder for temporary files.</param>
  /// <param name="report">Receives the progress from 0 to 1 or null.</param>
  /// <param name="isEnough">Returns whether the parts heard so far are enough, so the rest is not transcribed, or null to transcribe everything.</param>
  /// <param name="cancellationToken">Cancels the transcription.</param>
  /// <returns>The text with the times of its parts and the languages, the main one first.</returns>
  public async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string path, string folder, Action<double>? report, CancellationToken cancellationToken,
    Func<IReadOnlyList<Transcription>, bool>? isEnough = null)
  {
    var parts = await segmenter.Split(path, folder, cancellationToken).ConfigureAwait(false);
    var heard = new List<Transcription>();
    foreach (var part in parts)
    {
      var result = await Listen(endpoint, language, part.Path, cancellationToken).ConfigureAwait(false);
      heard.Add(await ListenToSkipped(endpoint, language, part.Path, part.End - part.Start, result, folder, cancellationToken).ConfigureAwait(false));
      report?.Invoke((double)heard.Count / parts.Count);
      if (isEnough?.Invoke(heard) ?? false)
      {
        break;
      }
    }

    var languages = heard
      .Where(part => part.Languages.Count > 0 && part.Text.WordCount() > 0)
      .GroupBy(part => part.Languages[0])
      .OrderByDescending(group => group.Sum(part => part.Text.WordCount()))
      .Select(group => group.Key)
      .ToList();
    if (language == null && languages.Count > 0 && new[] { languages[0] }.ToDetectedLanguageNames().ToTranscriptionLanguage() is { } main)
    {
      for (var index = 0; index < heard.Count; index++)
      {
        if (heard[index].Languages.Count > 0 && heard[index].Languages[0] != languages[0])
        {
          var again = await Listen(endpoint, main, parts[index].Path, cancellationToken).ConfigureAwait(false);
          heard[index] = IsBetter(again, heard[index]) ? again : heard[index];
        }
      }
    }

    return new Transcription
    {
      Text = string.Join(' ', heard.Select(part => part.Text).Where(text => text.Length > 0)),
      Languages = [.. languages.Where(l => heard.Any(part => part.Languages.Contains(l) && part.Text.Length > 0))],
      Segments = heard.All(part => part.Segments.Count > 0 || part.Text.Length == 0)
        ? [.. heard.SelectMany((part, index) => part.Segments.Select(segment => new TranscriptSegment
        {
          // models sometimes return times after the end of the part
          Start = Math.Min(parts[index].Start + segment.Start, parts[index].End),
          End = Math.Min(parts[index].Start + segment.End, parts[index].End),
          Text = segment.Text,
        }))]
        : [],
    };
  }

  private static bool IsBetter(Transcription again, Transcription before) =>
    again.Text.WordCount() > 0 && !again.Text.IsStuck()
    && (before.Text.WordCount() == 0 || (again.Certainty ?? double.MinValue) > (before.Certainty ?? double.MinValue));

  private async Task<Transcription> Listen(AiEndpoint endpoint, string? language, string path, CancellationToken cancellationToken)
  {
    Transcription? best = null;
    foreach (var temperature in Temperatures)
    {
      var result = await Send(endpoint, language, path, temperature, cancellationToken).ConfigureAwait(false);
      if (!result.Text.IsStuck())
      {
        return Clean(result);
      }

      best = best == null || result.Text.CompressionRatio() < best.Text.CompressionRatio() ? result : best;
    }

    return Clean(best!);
  }

  // models sometimes skip some sentences; the same words are heard, if the part is cut at the skipped place
  private async Task<Transcription> ListenToSkipped(
    AiEndpoint endpoint, string? language, string path, double duration, Transcription heard, string folder, CancellationToken cancellationToken)
  {
    if (SkippedAt(heard, duration) is not { } position)
    {
      return heard;
    }

    var first = await Listen(endpoint, language, await segmenter.Cut(path, folder, 0, position, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    var second = await Listen(endpoint, language, await segmenter.Cut(path, folder, position, duration - position, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    var certainties = new[] { first, second }.Where(half => half.Text.Length > 0).Select(half => half.Certainty ?? 0).ToList();
    var words = first.Text.WordCount() + second.Text.WordCount();
    if (words < heard.Text.WordCount() + MinSkippedWords || certainties.Min() < MinCertainty || first.Text.IsStuck() || second.Text.IsStuck())
    {
      return heard;
    }

    return new Transcription
    {
      Text = $"{first.Text} {second.Text}".Trim(),
      Languages = first.Text.WordCount() >= second.Text.WordCount() ? first.Languages : second.Languages,
      Certainty = certainties.Average(),
      Segments = [.. first.Segments, .. second.Segments.Select(segment => new TranscriptSegment { Start = position + segment.Start, End = position + segment.End, Text = segment.Text })],
    };
  }

  // returns the second to cut at, if a part contains a long gap or much less words than usual
  private static double? SkippedAt(Transcription heard, double duration)
  {
    if (duration < MinCheckedSeconds || heard.Segments.Count == 0)
    {
      return heard.Text.Length == 0 || duration < MinCheckedSeconds || heard.Text.WordCount() >= duration * MinWordsPerSecond ? null : duration / 2;
    }

    var ends = heard.Segments.Select(segment => segment.End).Prepend(0);
    var starts = heard.Segments.Select(segment => segment.Start).Append(duration);
    var (start, length) = ends.Zip(starts, (end, next) => (end, next - end)).MaxBy(gap => gap.Item2);
    return length >= MaxGap ? Math.Clamp(start + 0.5, MinHalf, duration - MinHalf)
      : heard.Text.WordCount() < duration * MinWordsPerSecond ? duration / 2 : null;
  }

  // long recordings need many requests, so a limit of the provider only delays them instead of starting the whole job again
  private async Task<Transcription> Send(AiEndpoint endpoint, string? language, string path, double temperature, CancellationToken cancellationToken)
  {
    for (var rejections = 1; ; rejections++)
    {
      try
      {
        return await client.Transcribe(endpoint, language, path, null, temperature, cancellationToken).ConfigureAwait(false);
      }
      catch (AiRequestException e) when (e.StatusCode == (int)HttpStatusCode.TooManyRequests && rejections < MaxRejections)
      {
        await (delay ?? Task.Delay)(TimeSpan.FromSeconds(10 * rejections), cancellationToken).ConfigureAwait(false);
      }
    }
  }

  // removes invented parts and marks without words, so text and times contain the same words
  private static Transcription Clean(Transcription transcription)
  {
    if (transcription.Segments.Count > 0)
    {
      transcription.Segments = [.. transcription.Segments.Where(segment => segment.Text.WordCount() > 0 && !segment.Text.IsInvented())];
      transcription.Text = string.Join(' ', transcription.Segments.Select(segment => segment.Text));
    }
    else if (transcription.Text.WordCount() == 0 || transcription.Text.IsInvented())
    {
      transcription.Text = string.Empty;
    }

    return transcription;
  }
}
