using System;
using System.Collections.Generic;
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
  /// Returns the next text without the words it repeats from the end of the previous text, as transcripts of overlapping audio segments do.
  /// At least three words must repeat. Case and punctuation are ignored.
  /// </summary>
  /// <param name="previous">The text of the previous segment.</param>
  /// <param name="next">The text of the next segment.</param>
  /// <param name="maxWords">The maximum number of repeated words searched.</param>
  public static string RemoveOverlap(string previous, string next, int maxWords = 40)
  {
    var tail = Words(previous).TakeLast(maxWords).ToArray();
    var head = Words(next).Take(maxWords).ToArray();
    for (var count = Math.Min(tail.Length, head.Length); count >= 3; count--)
    {
      if (tail.Skip(tail.Length - count).Select(Normalize).SequenceEqual(head.Take(count).Select(Normalize)))
      {
        return string.Join(' ', Words(next).Skip(count));
      }
    }

    return next.Trim();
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

  [GeneratedRegex(@"<think>.*?(</think>|$)", RegexOptions.Singleline)]
  private static partial Regex Thinking();

  [GeneratedRegex(@"^(title|titel|titre|título|titolo)\s*:\s*", RegexOptions.IgnoreCase)]
  private static partial Regex TitleLabel();
}
