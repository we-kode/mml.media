using Media.Application.Models.Ai;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Media.Application.Extensions;

/// <summary>
/// Text operations of the AI processing of transcripts.
/// </summary>
public static partial class TranscriptTextExtensions
{
  /// <summary>
  /// Average number of characters per token used to estimate token counts.
  /// </summary>
  public const double CharsPerToken = 3.5;

  /// <summary>
  /// Maximum number of words of a generated title.
  /// </summary>
  public const int MaxTitleWords = 7;

  /// <summary>
  /// Number of words of the first line, below which a title taken from the beginning of a text goes on with the next line.
  /// </summary>
  public const int MinBeginningWords = 4;

  /// <summary>
  /// Seconds without words, after which an empty line separates the lines of a transcript. Slowly sung texts need twice their usual pause.
  /// </summary>
  public const double Pause = 1.5;

  // lines are regarded as the same, if they share this part of their words
  private const double SharedWords = 0.55;
  private const int MinReturningWords = 4;
  private const int MaxComparedLines = 400;

  // number of pauses, from which on the usual pause of a text is known
  private const int MinGaps = 4;

  // values above are regarded as loops by Whisper too
  private const double MaxCompressionRatio = 2.4;
  private const int LoopTokens = 150;

  private static readonly char[] LabelMarks = ['[', ']', '*', '_', ':', ' '];
  private static readonly char[] TitleMarks = ['"', '\'', '“', '”', '„', '«', '»', '*', '#', ' '];

  /// <summary>
  /// Returns the estimated number of tokens of the text.
  /// </summary>
  /// <param name="text">The text.</param>
  public static int EstimateTokens(this string? text) => string.IsNullOrEmpty(text) ? 0 : (int)Math.Ceiling(text.Length / CharsPerToken);

  /// <summary>
  /// Splits the text into consecutive chunks of at most the given estimated tokens. Chunks end at paragraphs, lines, sentences or words, in this order of preference.
  /// </summary>
  /// <param name="text">The text.</param>
  /// <param name="maxTokens">The maximum estimated tokens of a chunk.</param>
  public static IList<string> SplitIntoChunks(this string text, int maxTokens)
  {
    var maxChars = Math.Max(1, (int)(maxTokens * CharsPerToken));
    var chunks = new List<string>();
    var current = new StringBuilder();
    foreach (var piece in Pieces(text.Trim(), maxChars))
    {
      if (current.Length > 0 && current.Length + piece.Length > maxChars)
      {
        chunks.Add(current.ToString().Trim());
        current.Clear();
      }

      current.Append(piece);
    }

    if (current.ToString().Trim() is { Length: > 0 } rest)
    {
      chunks.Add(rest);
    }

    return chunks;
  }

  /// <summary>
  /// Returns the last words of the text.
  /// </summary>
  /// <param name="text">The text.</param>
  /// <param name="words">The number of words.</param>
  public static string Tail(this string text, int words) => string.Join(' ', Words(text).TakeLast(words));

  /// <summary>
  /// Removes the reasoning some models return in think tags in front of the answer.
  /// </summary>
  /// <param name="text">The answer of the model.</param>
  public static string WithoutThinking(this string text) => Thinking().Replace(text, string.Empty).Trim();

  /// <summary>
  /// Returns the title of the answer of a model: the first line without label, quotes and closing punctuation, cut to at most seven words.
  /// Returns null if the answer contains no title.
  /// </summary>
  /// <param name="answer">The answer of the model.</param>
  public static string? ToTitle(this string answer)
  {
    var line = answer.WithoutThinking().Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
    if (line == null)
    {
      return null;
    }

    line = TitleLabel().Replace(line.Trim(TitleMarks), string.Empty);
    for (var previous = string.Empty; previous != line;)
    {
      previous = line;
      line = line.Trim(TitleMarks).TrimEnd('.', '!', ',', ';', ':');
    }

    var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(MaxTitleWords).ToArray();
    var title = string.Join(' ', words).TrimEnd('.', ',', ';', ':', '-');
    return title.Length > 0 ? title : null;
  }

  /// <summary>
  /// Returns the number of words of the text. Marks without letters or digits, e.g. "&gt;" or "-", are not counted.
  /// </summary>
  /// <param name="text">The text.</param>
  public static int WordCount(this string text) => Words(text).Count(word => word.Any(char.IsLetterOrDigit));

  /// <summary>
  /// Returns whether a transcription model got stuck: it repeats the same words again and again or returns only marks like notes.
  /// </summary>
  /// <param name="text">The transcribed text.</param>
  public static bool IsStuck(this string text) =>
    (text.WordCount() == 0 && text.Contains('♪')) || text.SplitIntoChunks(LoopTokens).Any(chunk => chunk.CompressionRatio() > MaxCompressionRatio);

  /// <summary>
  /// Returns how much smaller the text gets when it is compressed. Repeated words result in large values.
  /// </summary>
  /// <param name="text">The text.</param>
  public static double CompressionRatio(this string text)
  {
    var bytes = Encoding.UTF8.GetBytes(text);
    using var compressed = new MemoryStream();
    using (var stream = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
    {
      stream.Write(bytes);
    }

    return bytes.Length / (double)compressed.Length;
  }

  /// <summary>
  /// Returns whether the text of a part is not spoken, but invented by a transcription model for music or silence: credits of subtitles or the
  /// word music alone.
  /// </summary>
  /// <param name="text">The text of the part.</param>
  public static bool IsInvented(this string text) => Invented().IsMatch(text.Trim());

  /// <summary>
  /// Returns the raw text with one line for each spoken part and an empty line at each pause. The raw text is returned unchanged, if the times
  /// of its parts are unknown or the parts do not contain all of its words.
  /// </summary>
  /// <param name="transcript">The transcript.</param>
  public static string RawLines(this Transcript transcript)
  {
    if (transcript.Segments.Count == 0 || transcript.Segments.Sum(s => s.Text.WordCount()) != transcript.RawText.WordCount())
    {
      return transcript.RawText;
    }

    var gaps = transcript.Segments.Zip(transcript.Segments.Skip(1), (previous, next) => next.Start - previous.End).Order().ToList();
    var pause = gaps.Count < MinGaps ? Pause : Math.Max(Pause, 2 * gaps[gaps.Count / 2]);
    var text = new StringBuilder(transcript.Segments[0].Text.Trim());
    foreach (var (previous, next) in transcript.Segments.Zip(transcript.Segments.Skip(1)))
    {
      text.Append(next.Start - previous.End >= pause ? "\n\n" : "\n").Append(next.Text.Trim());
    }

    return text.ToString();
  }

  /// <summary>
  /// Returns the text as it is spoken: the prepared text or, if the prepared text is only a summary or missing, the raw text.
  /// </summary>
  /// <param name="transcript">The transcript.</param>
  public static string SpokenText(this Transcript transcript) =>
    transcript.PreparedText is { } prepared && prepared.WithoutLabels().WordCount() >= transcript.RawText.WordCount() * 0.8 ? prepared : transcript.RawLines();

  /// <summary>
  /// Returns the text with every section label in square brackets alone on its own line. Headings and bold lines in Markdown become labels,
  /// and a line starting with a label is split at its further labels.
  /// </summary>
  /// <param name="text">The answer of the model.</param>
  public static string NormalizeLabels(this string text) => string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').SelectMany(LabelLines));

  /// <summary>
  /// Returns the text without the lines, which are a section label.
  /// </summary>
  /// <param name="text">The text.</param>
  public static string WithoutLabels(this string text) => string.Join('\n', text.Split('\n').Where(line => !LabelLine().IsMatch(line)));

  /// <summary>
  /// Returns the title taken from the beginning of the text: the first line or sentence without punctuation, at most the first seven words.
  /// A very short line is continued with the next one. Returns null if the text contains no words.
  /// </summary>
  /// <param name="text">The text.</param>
  public static string? ToBeginningTitle(this string text)
  {
    var title = new List<string>();
    foreach (var sentence in text.WithoutLabels().Split('\n').SelectMany(line => Sentence().Split(line)))
    {
      title.AddRange(Words(sentence).Select(word => Punctuation().Replace(word, string.Empty)).Where(word => word.Any(char.IsLetterOrDigit)));
      if (title.Count >= MinBeginningWords)
      {
        break;
      }
    }

    return title.Count == 0 ? null : string.Join(' ', title.Take(MaxTitleWords));
  }

  /// <summary>
  /// Returns the whole text, if it has at most the given estimated tokens, otherwise its beginning, middle and end.
  /// </summary>
  /// <param name="text">The text.</param>
  /// <param name="maxTokens">The maximum estimated tokens.</param>
  public static string Sample(this string text, int maxTokens)
  {
    if (text.EstimateTokens() <= maxTokens)
    {
      return text;
    }

    var chunks = text.SplitIntoChunks(maxTokens / 3);
    return string.Join("\n\n", new[] { 0, chunks.Count / 2, chunks.Count - 1 }.Distinct().Select(index => chunks[index]));
  }

  /// <summary>
  /// Returns the lines, which return later in the text with nearly the same words, e.g. those of a chorus, in the order they are first sung.
  /// </summary>
  /// <param name="text">The text with one line for each spoken part.</param>
  public static IList<string> ReturningLines(this string text)
  {
    var lines = text.Split('\n')
      .Select(line => (Text: line.Trim(), Words: WordSet(line)))
      .Where(line => line.Words.Count >= MinReturningWords)
      .ToList();
    var returning = new List<(string Text, HashSet<string> Words)>();
    for (var index = 0; index < lines.Count && index < MaxComparedLines; index++)
    {
      var line = lines[index];
      if (!returning.Any(known => AreSimilar(known.Words, line.Words)) && lines.Skip(index + 1).Take(MaxComparedLines).Any(later => AreSimilar(later.Words, line.Words)))
      {
        returning.Add(line);
      }
    }

    return [.. returning.Select(line => line.Text)];
  }

  /// <summary>
  /// Returns the text with every block of at least two returning lines as a paragraph of its own, so a chorus sung without a pause is separated
  /// from the verses and a pause within the chorus does not split it.
  /// </summary>
  /// <param name="text">The text with one line for each spoken part.</param>
  /// <param name="returning">The returning lines of the text.</param>
  public static string SeparateReturning(this string text, IList<string> returning)
  {
    var known = returning.Select(WordSet).ToList();
    var lines = new List<(string Text, HashSet<string> Words, bool AfterPause)>();
    var pause = false;
    foreach (var line in text.Split('\n').Select(line => line.Trim()))
    {
      if (line.Length > 0)
      {
        lines.Add((line, WordSet(line), pause));
      }

      pause = line.Length == 0;
    }

    var marks = lines.Select(line => known.Any(words => AreSimilar(words, line.Words))).ToArray();
    for (var index = 1; index < marks.Length - 1; index++)
    {
      // a line between two returning ones was only misheard
      marks[index] |= marks[index - 1] && marks[index + 1] && !lines[index].AfterPause && !lines[index + 1].AfterPause;
    }

    var result = new StringBuilder();
    for (var start = 0; start < lines.Count;)
    {
      var end = start + 1;
      while (end < lines.Count && marks[end] == marks[start] && !(marks[start] && AreSimilar(lines[end].Words, lines[start].Words)))
      {
        end++;
      }

      // single returning lines, e.g. the last line of each stanza, stay where they are
      var isBlock = marks[start] && end - start > 1;
      for (var index = start; index < end; index++)
      {
        var separated = index == start ? isBlock || lines[index].AfterPause || EndsBlock(index) : !isBlock && lines[index].AfterPause;
        result.Append(result.Length == 0 ? string.Empty : separated ? "\n\n" : "\n").Append(lines[index].Text);
      }

      start = end;
    }

    return result.ToString();

    bool EndsBlock(int index) => index > 1 && marks[index - 1] && marks[index - 2];
  }

  private static HashSet<string> WordSet(string line) => [.. Words(line).Select(Normalize).Where(word => word.Length > 0)];

  private static bool AreSimilar(HashSet<string> first, HashSet<string> second) =>
    first.Count(second.Contains) >= SharedWords * Math.Max(first.Count, second.Count);

  private static IEnumerable<string> LabelLines(string line)
  {
    var trimmed = line.Trim();
    if (MarkdownHeading().Match(trimmed) is { Success: true } heading)
    {
      return [$"[{heading.Groups[1].Value.Trim(LabelMarks)}]"];
    }

    var plain = BoldLabel().Replace(trimmed, "$1");
    return plain.StartsWith('[') && Label().Matches(plain) is { Count: > 0 } labels && labels[0].Index == 0
      ? Label().Split(plain).Select(part => part.Trim()).Where(part => part.Length > 0)
      : [line];
  }

  private static IEnumerable<string> Pieces(string text, int maxChars)
  {
    foreach (var paragraph in Paragraph().Split(text).Where(p => p.Trim().Length > 0))
    {
      var block = paragraph.TrimEnd() + "\n\n";
      if (block.Length <= maxChars)
      {
        yield return block;
        continue;
      }

      foreach (var sentence in Sentence().Split(paragraph).Where(s => s.Length > 0))
      {
        if (sentence.Length < maxChars)
        {
          yield return sentence + " ";
          continue;
        }

        foreach (var word in sentence.Split(' '))
        {
          yield return word.Length <= maxChars ? word + " " : word[..maxChars];
        }
      }

      yield return "\n\n";
    }
  }

  private static string[] Words(string text) => text.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);

  private static string Normalize(string word) => new([.. word.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

  [GeneratedRegex(@"\n\s*\n")]
  private static partial Regex Paragraph();

  [GeneratedRegex(@"(?<=[\.\!\?\n])\s*")]
  private static partial Regex Sentence();

  // "## Chorus", "**Chorus**" or "**Chorus:**" alone on a line
  [GeneratedRegex(@"^(?:#{1,6}\s+|(?=(?:\*\*|__)[^*_]+(?:\*\*|__):?$))(.{1,60})$")]
  private static partial Regex MarkdownHeading();

  // "**[Chorus]**" anywhere in a line
  [GeneratedRegex(@"(?:\*\*|__)(\[[^\[\]]{1,60}\]):?(?:\*\*|__)")]
  private static partial Regex BoldLabel();

  [GeneratedRegex(@"(\[[^\[\]]{1,60}\]):?")]
  private static partial Regex Label();

  [GeneratedRegex(@"^\s*\[[^\[\]]{1,60}\]:?\s*$")]
  private static partial Regex LabelLine();

  // marks at the start or end of a word, so marks within words like "geht's" or "E-Mail" stay
  [GeneratedRegex(@"^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$")]
  private static partial Regex Punctuation();

  [GeneratedRegex(@"^\W*(untertitel(ung)?\b.{0,40}\b(zdf|ard|wdr|swr|ndr|mdr|br|funk|amara).*|.*\bamara\.org\b.*|(редактор )?субтитр.*|продолжение следует|musik|music|музыка|музика)\W*$", RegexOptions.IgnoreCase)]
  private static partial Regex Invented();

  [GeneratedRegex(@"<think>.*?(</think>|$)", RegexOptions.Singleline)]
  private static partial Regex Thinking();

  [GeneratedRegex(@"^(title|titel|titre|título|titolo)\s*:\s*", RegexOptions.IgnoreCase)]
  private static partial Regex TitleLabel();
}
