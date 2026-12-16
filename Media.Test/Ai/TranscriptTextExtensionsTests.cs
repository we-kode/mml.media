using Media.Application.Extensions;
using System.Linq;
using Xunit;

namespace Media.Test.Ai;

public class TranscriptTextExtensionsTests
{
  [Fact]
  public void SplitIntoChunks_KeepsAllTextAndRespectsTheSize()
  {
    var text = string.Join("\n\n", Enumerable.Range(1, 40).Select(i => $"Paragraph {i}. " + string.Join(' ', Enumerable.Repeat("word", 30))));

    var chunks = text.SplitIntoChunks(100);

    Assert.True(chunks.Count > 1);
    Assert.All(chunks, chunk => Assert.True(chunk.Length <= 100 * TranscriptTextExtensions.CharsPerToken));
    Assert.Equal(text.Split(' ', '\n').Count(w => w.Length > 0), chunks.Sum(c => c.Split(' ', '\n').Count(w => w.Length > 0)));
    Assert.StartsWith("Paragraph 1.", chunks[0]);
  }

  [Fact]
  public void SplitIntoChunks_SplitsLongParagraphsAtSentences()
  {
    var text = string.Join(' ', Enumerable.Range(1, 30).Select(i => $"This is sentence number {i}."));

    var chunks = text.SplitIntoChunks(30);

    Assert.All(chunks, chunk => Assert.EndsWith(".", chunk));
    Assert.Equal(text, string.Join(' ', chunks));
  }

  [Fact]
  public void SplitIntoChunks_ReturnsShortTextAsOneChunk()
  {
    Assert.Equal(["Short text."], "Short text.".SplitIntoChunks(1000));
  }

  [Theory]
  [InlineData("the quick brown fox jumps", "Brown fox jumps over the dog", "over the dog")]
  [InlineData("we sing together, now", "Together now we stand", "Together now we stand")]
  [InlineData("one two three four", "five six", "five six")]
  public void RemoveOverlap_RemovesAtLeastThreeRepeatedWords(string previous, string next, string expected)
  {
    Assert.Equal(expected, TranscriptTextExtensions.RemoveOverlap(previous, next));
  }

  [Fact]
  public void Tail_ReturnsTheLastWords()
  {
    Assert.Equal("c d", "a b\nc d".Tail(2));
  }

  [Theory]
  [InlineData("Amazing Grace", "Amazing Grace")]
  [InlineData("Title: \"Amazing Grace\".", "Amazing Grace")]
  [InlineData("<think>The song is about grace.</think>\n„Amazing Grace“\nSecond line", "Amazing Grace")]
  [InlineData("one two three four five six seven eight nine", "one two three four five six seven")]
  [InlineData("**Titel: Ein Lied für dich!**", "Ein Lied für dich")]
  public void ToTitle_ReturnsOneLineOfAtMostSevenWords(string answer, string expected)
  {
    Assert.Equal(expected, answer.ToTitle());
  }

  [Theory]
  [InlineData("")]
  [InlineData("<think>only reasoning</think>")]
  [InlineData("\"\"")]
  public void ToTitle_ReturnsNullWithoutTitle(string answer)
  {
    Assert.Null(answer.ToTitle());
  }

  [Fact]
  public void WithoutThinking_RemovesUnfinishedReasoning()
  {
    Assert.Equal("Answer", "<think>a\nb</think>Answer".WithoutThinking());
    Assert.Equal(string.Empty, "<think>cut off".WithoutThinking());
  }

  [Fact]
  public void WordCount_IgnoresMarks()
  {
    Assert.Equal(4, "> Amazing grace\n- how sweet".WordCount());
  }
}
