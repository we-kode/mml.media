using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Ai;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiProcessorTests
{
  private readonly Guid recordId = Guid.NewGuid();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<ITranscriptRepository> transcripts = new();
  private readonly Mock<IRecordService> records = new();
  private readonly Mock<IAiClient> client = new();
  private readonly Mock<IAudioSegmenter> segmenter = new();
  private readonly Mock<IVectorStore> vectors = new();
  private readonly List<(string System, string User)> chats = [];
  private Transcript? stored;
  private string spoken = "Amazing grace how sweet the sound.";

  public AiProcessorTests()
  {
    transcripts.Setup(t => t.Get(recordId)).Returns(() => stored);
    transcripts.Setup(t => t.Save(It.IsAny<Transcript>(), It.IsAny<bool>(), It.IsAny<bool>()))
      .Returns((Transcript t, bool edited, bool force) =>
      {
        if (!edited && !force && stored?.EditedAt != null)
        {
          return false;
        }

        stored = new Transcript { RecordId = t.RecordId, RawText = t.RawText, Segments = t.Segments, PreparedText = t.PreparedText, Prompt = t.Prompt, EditedAt = edited ? DateTime.UtcNow : null };
        return true;
      });
    client.Setup(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<double>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new Transcription { Text = spoken });
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        return system == AiPrompts.Title ? ("Amazing Grace", false)
          : system == AiPrompts.Outline ? ("One song about grace.", false)
          : system == AiPrompts.Notes || system == AiPrompts.Condense ? ($"notes {chats.Count}", false)
          : ($"prepared {chats.Count} {Part(user)}", false);
      });
    segmenter.Setup(s => s.Split(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string path, string _, CancellationToken _) => [(path, 0, 10)]);
    client.Setup(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiEndpoint _, IList<string> texts, CancellationToken _) => [.. texts.Select(_ => new[] { 1f, 0f })]);
  }

  private static string Part(string user) =>
    user.Contains("transcript:\n") ? user[(user.LastIndexOf("transcript:\n", StringComparison.Ordinal) + 12)..] : user;

  private AiProcessor Create() => new(ai.Object, transcripts.Object, records.Object, client.Object, segmenter.Object, vectors.Object);

  private static AiConfiguration Configuration(int context = 8192) => new()
  {
    Enabled = true,
    TitleGeneration = true,
    Transcription = new AiEndpoint("http://stt", "whisper", null),
    Chat = new AiEndpoint("http://llm", "model", null),
    Embedding = new AiEndpoint("http://emb", "embed", null),
    ContextTokens = context,
    ReasoningMode = AiReasoningMode.Effort,
    ReasoningEffort = "none",
  };

  private void Plan(AiPrompt? prompt, bool generateTitle = true) =>
    ai.Setup(a => a.Plan(recordId)).Returns(new AiRecordPlan(recordId, "250101-recording", "/records/x", true, prompt, generateTitle));

  private AiJob Job(AiJobStep step = AiJobStep.Transcribe, bool force = false) => new() { RecordId = recordId, Step = step, Force = force };

  private static readonly AiPrompt Song = new("Song", AiPrompts.BuiltIn[0].Prompt, AiPromptMode.Format);

  [Fact]
  public async Task Process_TranscribesPreparesTitlesAndEmbedsAShortRecording()
  {
    Plan(Song);
    vectors.Setup(v => v.IsAvailable).Returns(true);

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal(spoken, stored!.RawText);
    Assert.StartsWith("prepared 1 ", stored.PreparedText);
    Assert.Equal("Song", stored.Prompt);
    Assert.Equal(2, chats.Count);
    Assert.Single(chats, c => c.System == AiPrompts.Title);
    records.Verify(r => r.ApplyGeneratedTitle(recordId, "Amazing Grace"), Times.Once);
    vectors.Verify(v => v.Replace(recordId, "embed", It.Is<IList<(string, float[])>>(c => c.Count == 1)), Times.Once);
    ai.Verify(a => a.Remove(recordId), Times.Once);
  }

  [Fact]
  public async Task Process_ReportsTheProgressOfEveryStep()
  {
    Plan(Song);
    vectors.Setup(v => v.IsAvailable).Returns(true);
    var reported = new List<double>();
    var progress = new Mock<IProgress<double>>();
    progress.Setup(p => p.Report(It.IsAny<double>())).Callback<double>(reported.Add);

    await Create().Process(Job(), Configuration(), false, progress.Object, CancellationToken.None);

    Assert.All(reported, value => Assert.InRange(value, 0, 1));
    Assert.Equal(1, reported[reported.IndexOf(0) - 1]);
    Assert.Equal(3, reported.Count(value => value == 0));
    Assert.Equal(1, reported[^1]);
  }

  [Fact]
  public async Task Process_RemovesThePreparationOfAGenreOnlyTranscribedNow()
  {
    Plan(null, generateTitle: false);
    stored = new Transcript { RecordId = recordId, RawText = spoken, PreparedText = "old", Prompt = "Song" };

    await Create().Process(Job(AiJobStep.Prepare), Configuration(), false, null, CancellationToken.None);

    Assert.Null(stored!.PreparedText);
    Assert.Null(stored.Prompt);
    Assert.Equal(spoken, stored.RawText);
    Assert.Empty(chats);
  }

  [Fact]
  public async Task Process_StopsAfterTheTranscriptionWithASingleStep()
  {
    Plan(Song);
    var job = Job();

    await Create().Process(job, Configuration(), true, null, CancellationToken.None);

    Assert.Equal(spoken, stored!.RawText);
    Assert.Null(stored.PreparedText);
    Assert.Equal(AiJobStep.Prepare, job.Step);
    Assert.Empty(chats);
    ai.Verify(a => a.Remove(recordId), Times.Never);
  }

  [Fact]
  public async Task Process_PreparesOnlyWithASingleStep()
  {
    Plan(Song);
    stored = new Transcript { RecordId = recordId, RawText = spoken };
    var job = Job(AiJobStep.Prepare);

    await Create().Process(job, Configuration(), true, null, CancellationToken.None);

    Assert.StartsWith("prepared 1 ", stored!.PreparedText);
    Assert.Equal(AiJobStep.Title, job.Step);
    Assert.DoesNotContain(chats, c => c.System == AiPrompts.Title);
    ai.Verify(a => a.Remove(recordId), Times.Never);
  }

  [Fact]
  public async Task Process_OnlyTranscribesWithoutPromptAndKeepsAnExistingTitle()
  {
    Plan(null, generateTitle: false);

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Null(stored!.PreparedText);
    Assert.Empty(chats);
    records.Verify(r => r.ApplyGeneratedTitle(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Process_FormatsALongRecordingAsOneWorkWithOneTitle()
  {
    Plan(Song);
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Line {i} of the long song."));

    await Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None);

    var outlines = chats.Count(c => c.System == AiPrompts.Outline);
    var parts = chats.Where(c => c.System.StartsWith(Song.Text)).ToList();
    Assert.True(outlines > 1);
    Assert.True(parts.Count > 1);
    Assert.All(parts, p => Assert.Contains("One song about grace.", p.User));
    Assert.Contains("This is the first part.", parts[0].User);
    Assert.DoesNotContain("This is the first part.", parts[1].User);
    Assert.Contains("of the long song.", parts[1].User[..parts[1].User.IndexOf("Next part", StringComparison.Ordinal)]);
    Assert.Single(chats, c => c.System == AiPrompts.Title);
    records.Verify(r => r.ApplyGeneratedTitle(recordId, It.IsAny<string>()), Times.Once);
    Assert.Equal(parts.Count, stored!.PreparedText!.Split("\n\n").Length);
  }

  [Fact]
  public async Task Process_SplitsAPartWhoseAnswerWasCutOff()
  {
    Plan(Song, generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Line {i} of the long song."));
    var cutOff = false;
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        if (system == AiPrompts.Outline)
        {
          return ("Outline", false);
        }

        // the first part is cut off once, then answered in halves
        var truncated = !cutOff && user.Contains("This is the first part.");
        cutOff |= truncated;
        return (truncated ? "cut" : "ok", truncated);
      });

    await Create().Process(Job(), Configuration(context: 3072), false, null, CancellationToken.None);

    Assert.True(cutOff);
    Assert.DoesNotContain("cut", stored!.PreparedText);
  }

  [Fact]
  public async Task Process_FormatsAgainAPartWhoseAnswerLeftOutContent()
  {
    Plan(Song, generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Line {i} of the long song."));
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        if (system == AiPrompts.Outline)
        {
          return ("Outline", false);
        }

        // the model drops the second half of every part
        var words = Part(user).Split(' ');
        return (string.Join(' ', words.Take(words.Length / 2)), false);
      });

    await Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None);

    Assert.Equal(spoken.WordCount(), stored!.PreparedText!.WordCount());
    Assert.Contains("Line 600 of the long song.", stored.PreparedText);
  }

  [Fact]
  public async Task Process_FormatsAgainAPartWhoseAnswerRepeatedContent()
  {
    Plan(Song, generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Line {i} of the long song."));
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        return system == AiPrompts.Outline ? ("Outline", false) : ($"{Part(user)}\n> {Part(user)}", false);
      });

    await Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None);

    Assert.Equal(spoken.WordCount(), stored!.PreparedText!.WordCount());
  }

  [Fact]
  public async Task Process_SummarizesALongSpeechWithNotes()
  {
    var speech = AiPrompts.BuiltIn[2];
    Plan(new AiPrompt(speech.Name, speech.Prompt, speech.Mode), generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Point {i} of the long speech."));

    await Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None);

    Assert.True(chats.Count(c => c.System == AiPrompts.Notes) > 1);
    var final = chats.Last(c => c.System.StartsWith(speech.Prompt));
    Assert.Contains("Notes of all parts", final.User);
    Assert.StartsWith($"prepared {chats.IndexOf(final) + 1} ", stored!.PreparedText);
  }

  [Fact]
  public async Task Process_TitlesALongSpeechByItsSummary()
  {
    var speech = AiPrompts.BuiltIn[2];
    Plan(new AiPrompt(speech.Name, speech.Prompt, speech.Mode));
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Point {i} of the long speech."));
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.Is<string>(system => system.StartsWith(speech.Prompt)), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(("The summary", false));

    await Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None);

    Assert.Equal("The summary", Assert.Single(chats, c => c.System == AiPrompts.Title).User);
  }

  [Fact]
  public async Task Process_NeverReplacesATranscriptEditedByAnAdmin()
  {
    Plan(Song);
    vectors.Setup(v => v.IsAvailable).Returns(true);
    stored = new Transcript { RecordId = recordId, RawText = "edited", EditedAt = DateTime.UtcNow };

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal("edited", stored.RawText);
    client.Verify(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<double>(), It.IsAny<CancellationToken>()), Times.Never);
    Assert.Empty(chats);
    vectors.Verify(v => v.Replace(recordId, "embed", It.IsAny<IList<(string, float[])>>()), Times.Once);
  }

  [Fact]
  public async Task Process_KeepsATranscriptEditedByAnAdminDuringThePreparation()
  {
    Plan(Song);
    vectors.Setup(v => v.IsAvailable).Returns(true);
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        stored = new Transcript { RecordId = recordId, RawText = "edited", PreparedText = "edited by admin", EditedAt = DateTime.UtcNow };
        return ("prepared by AI", false);
      });

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal("edited by admin", stored!.PreparedText);
    Assert.DoesNotContain(chats, c => c.System == AiPrompts.Title);
    vectors.Verify(v => v.Replace(recordId, "embed", It.Is<IList<(string Content, float[] Vector)>>(c => c[0].Content == "edited by admin")), Times.Once);
  }

  [Fact]
  public async Task Process_ReplacesAnEditedTranscriptIfForced()
  {
    Plan(null, generateTitle: false);
    stored = new Transcript { RecordId = recordId, RawText = "edited", EditedAt = DateTime.UtcNow };

    await Create().Process(Job(force: true), Configuration(), false, null, CancellationToken.None);

    Assert.Equal(spoken, stored.RawText);
    Assert.Null(stored.EditedAt);
  }

  [Fact]
  public async Task Process_RemovesTheJobOfADeletedRecord()
  {
    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    ai.Verify(a => a.Remove(recordId), Times.Once);
    client.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Process_FailsPermanentlyIfTheContextIsTooSmallForThePrompt()
  {
    Plan(new AiPrompt("Custom", new string('x', 7000), AiPromptMode.Format));
    spoken = string.Join(' ', Enumerable.Range(1, 600).Select(i => $"Line {i}."));

    var exception = await Assert.ThrowsAsync<AiRequestException>(() => Create().Process(Job(), Configuration(context: 2048), false, null, CancellationToken.None));

    Assert.True(exception.Permanent);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public async Task Process_FormatsTheLinesOfTheParts(int template)
  {
    var builtIn = AiPrompts.BuiltIn[template];
    Plan(new AiPrompt(builtIn.Name, builtIn.Prompt, builtIn.Mode), generateTitle: false);
    client.Setup(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<double>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Transcription
    {
      Text = "Amazing grace how sweet the sound",
      Segments = [new() { Start = 0, End = 3, Text = "Amazing grace" }, new() { Start = 6, End = 9, Text = "how sweet the sound" }],
    });

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal("Amazing grace\n\nhow sweet the sound", chats[0].User);
    Assert.Equal("Amazing grace how sweet the sound", stored!.RawText);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public async Task Process_FormatsASongOrPoemAgainAsAWholeWithTheReason(int template)
  {
    var builtIn = AiPrompts.BuiltIn[template];
    Plan(new AiPrompt(builtIn.Name, builtIn.Prompt, builtIn.Mode), generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 60).Select(i => $"Line {i} of the song."));
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        return (chats.Count == 1 ? "[Verse 1]\nLine 1" : $"**[Verse 1]**\n{user}", false);
      });

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal(2, chats.Count);
    Assert.All(chats, chat => Assert.StartsWith(builtIn.Prompt, chat.System));
    Assert.Equal(spoken, chats[1].User);
    Assert.Contains("it has 2 words without labels, but the transcript has 300", chats[1].System);
    Assert.Equal($"[Verse 1]\n{spoken}", stored!.PreparedText);
  }

  [Fact]
  public async Task Process_NamesTheReturningLinesAndLocalizesTheLabels()
  {
    Plan(Song, generateTitle: false);
    string[] lines = ["Wer gibt den Frieden der Welt?", "Der Friede für uns ist Jesus Christus.", "Suchst du die Hoffnung und das Licht?", "Der Friedefürst ist Jesus Christus."];
    client.Setup(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<double>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Transcription
    {
      Text = string.Join(' ', lines),
      Segments = [.. lines.Select((line, index) => new TranscriptSegment { Start = index, End = index + 1, Text = line })],
    });
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        return ($"[Verse 1]\n{user}", false);
      });

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Contains("is no chorus:\nDer Friede für uns ist Jesus Christus.\nThe first block, which starts with \"Wer gibt den Frieden der Welt?\"", chats[0].System.ReplaceLineEndings("\n"));
    Assert.StartsWith("[Strophe 1]\n", stored!.PreparedText);
  }

  [Fact]
  public async Task Process_KeepsTheTextOfASongTheModelNeverAnswersCompletely()
  {
    Plan(Song, generateTitle: false);
    spoken = string.Join(' ', Enumerable.Range(1, 60).Select(i => $"Line {i} of the song."));
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((AiConfiguration _, string system, string user, CancellationToken _) =>
      {
        chats.Add((system, user));
        return ("Line 1", false);
      });

    await Create().Process(Job(), Configuration(), false, null, CancellationToken.None);

    Assert.Equal(2, chats.Count);
    Assert.Equal(spoken, stored!.PreparedText);
  }

  [Fact]
  public async Task Process_TakesTheTitleFromTheBeginningWithoutChatModel()
  {
    ai.Setup(a => a.Plan(recordId)).Returns(new AiRecordPlan(recordId, "250101-recording", "/records/x", true, null, true, AiTitleMode.Beginning));
    var configuration = Configuration();
    configuration.Chat = new AiEndpoint(string.Empty, string.Empty, null);

    await Create().Process(Job(), configuration, false, null, CancellationToken.None);

    records.Verify(r => r.ApplyGeneratedTitle(recordId, "Amazing grace how sweet the sound"), Times.Once);
    Assert.Empty(chats);
  }
}
