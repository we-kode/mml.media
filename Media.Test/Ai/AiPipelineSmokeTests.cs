using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Services.Ai;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

/// <summary>
/// Runs the preparation, title generation and embedding against a real OpenAI compatible server, whose base URL is set in the environment
/// variable MEDIA_TEST_AI_URL. The chat and embedding models are set in MEDIA_TEST_AI_CHAT_MODEL and MEDIA_TEST_AI_EMBEDDING_MODEL.
/// The transcription is replaced by a long text.
/// </summary>
public class AiPipelineSmokeTests
{
  private static readonly string? Url = Environment.GetEnvironmentVariable("MEDIA_TEST_AI_URL");

  private const string Verses = """
    Amazing grace how sweet the sound that saved a wretch like me
    I once was lost but now am found was blind but now I see
    Twas grace that taught my heart to fear and grace my fears relieved
    How precious did that grace appear the hour I first believed
    Through many dangers toils and snares I have already come
    Tis grace hath brought me safe thus far and grace will lead me home
    The Lord has promised good to me his word my hope secures
    He will my shield and portion be as long as life endures
    """;

  [Fact]
  public async Task Process_PreparesALongSongAsOneWorkWithOneShortTitle()
  {
    Assert.SkipWhen(string.IsNullOrEmpty(Url), "MEDIA_TEST_AI_URL is not set.");
    var recordId = Guid.NewGuid();
    var raw = string.Join(' ', Enumerable.Repeat(Verses.ReplaceLineEndings(" "), 24));
    Transcript? stored = null;
    string? title = null;
    IList<(string Content, float[] Vector)>? embedded = null;

    var ai = new Mock<IAiRepository>();
    var song = AiPrompts.BuiltIn[0];
    ai.Setup(a => a.Plan(recordId)).Returns(new AiRecordPlan(recordId, "220424-011", "/records/x", true, new AiPrompt(song.Name, song.Prompt, song.Mode), true));
    var transcripts = new Mock<ITranscriptRepository>();
    transcripts.Setup(t => t.Get(recordId)).Returns(() => stored);
    transcripts.Setup(t => t.Save(It.IsAny<Transcript>(), It.IsAny<bool>(), It.IsAny<bool>())).Returns((Transcript t, bool _, bool _) =>
    {
      stored = t;
      return true;
    });
    var records = new Mock<IRecordService>();
    records.Setup(r => r.ApplyGeneratedTitle(recordId, It.IsAny<string>())).Callback<Guid, string>((_, t) => title = t).Returns(Task.CompletedTask);
    var segmenter = new Mock<IAudioSegmenter>();
    segmenter.Setup(s => s.Split(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([("segment.mp3", 0, 10)]);
    var client = new AiClient(new HttpClient { Timeout = TimeSpan.FromMinutes(20) });
    var transcription = new Mock<IAiClient>();
    transcription.Setup(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<double>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Transcription { Text = raw });
    transcription.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns((AiConfiguration c, string s, string u, CancellationToken t) => client.Chat(c, s, u, t));
    transcription.Setup(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>()))
      .Returns((AiEndpoint e, IList<string> texts, CancellationToken t) => client.Embed(e, texts, t));
    var vectors = new Mock<IVectorStore>();
    vectors.Setup(v => v.IsAvailable).Returns(true);
    vectors.Setup(v => v.Replace(recordId, It.IsAny<string>(), It.IsAny<IList<(string Content, float[] Vector)>>()))
      .Callback<Guid, string, IList<(string Content, float[] Vector)>>((_, _, chunks) => embedded = chunks)
      .Returns(Task.CompletedTask);
    var configuration = new AiConfiguration
    {
      Enabled = true,
      TitleGeneration = true,
      Transcription = new AiEndpoint(Url!, "whisper", null),
      Chat = new AiEndpoint(Url!, Environment.GetEnvironmentVariable("MEDIA_TEST_AI_CHAT_MODEL") ?? string.Empty, null),
      Embedding = new AiEndpoint(Url!, Environment.GetEnvironmentVariable("MEDIA_TEST_AI_EMBEDDING_MODEL") ?? string.Empty, null),
      ContextTokens = 4096,
      ReasoningMode = AiReasoningMode.Effort,
      ReasoningEffort = "low",
    };

    await new AiProcessor(ai.Object, transcripts.Object, records.Object, transcription.Object, segmenter.Object, vectors.Object)
      .Process(new AiJob { RecordId = recordId }, configuration, false, null, CancellationToken.None);

    Assert.False(string.IsNullOrWhiteSpace(stored!.PreparedText));
    Assert.Contains("grace", stored.PreparedText, StringComparison.OrdinalIgnoreCase);
    Assert.NotNull(title);
    Assert.InRange(title!.WordCount(), 1, TranscriptTextExtensions.MaxTitleWords);
    Assert.NotEmpty(embedded!);
    Console.WriteLine($"Title: {title}\n{stored.PreparedText}");
  }

  /// <summary>
  /// Transcribes the recordings, whose paths are set in MEDIA_TEST_AUDIO separated by semicolons, with the server of MEDIA_TEST_STT_URL and the
  /// model of MEDIA_TEST_STT_MODEL. The texts are written next to the path of MEDIA_TEST_STT_OUTPUT.
  /// </summary>
  [Fact]
  public async Task Transcribe_NeverGetsStuckInRealRecordings()
  {
    var url = Environment.GetEnvironmentVariable("MEDIA_TEST_STT_URL");
    Assert.SkipWhen(string.IsNullOrEmpty(url), "MEDIA_TEST_STT_URL is not set.");
    var endpoint = new AiEndpoint(url!, Environment.GetEnvironmentVariable("MEDIA_TEST_STT_MODEL") ?? string.Empty, null);
    var output = Environment.GetEnvironmentVariable("MEDIA_TEST_STT_OUTPUT");
    var transcriber = new AiTranscriber(new AiClient(new HttpClient { Timeout = TimeSpan.FromMinutes(5) }), new Media.Infrastructure.IO.AudioSegmenter());
    foreach (var path in Environment.GetEnvironmentVariable("MEDIA_TEST_AUDIO")!.Split(';'))
    {
      var folder = TestEnvironment.CreateTempFolder();
      try
      {
        var result = await transcriber.Transcribe(endpoint, null, path, folder, null, CancellationToken.None);

        if (!string.IsNullOrEmpty(output))
        {
          var text = new Transcript { RawText = result.Text, Segments = result.Segments }.RawLines();
          await System.IO.File.WriteAllTextAsync($"{output}{System.IO.Path.GetFileName(path)}.txt", $"{string.Join(',', result.Languages)}\n{text.ToBeginningTitle()}\n\n{text}");
        }

        Assert.False(result.Text.IsStuck(), path);
        Assert.Equal(result.Text.WordCount(), result.Segments.Sum(s => s.Text.WordCount()));
      }
      finally
      {
        System.IO.Directory.Delete(folder, recursive: true);
      }
    }
  }
}
