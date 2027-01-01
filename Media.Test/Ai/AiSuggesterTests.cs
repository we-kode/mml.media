using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Services.Ai;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiSuggesterTests
{
  private static readonly AiEndpoint None = new(string.Empty, string.Empty, null);
  private readonly Guid recordId = Guid.NewGuid();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<ITranscriptRepository> transcripts = new();
  private readonly Mock<IAiClient> client = new();
  private readonly Mock<IAudioSegmenter> segmenter = new();
  private readonly List<(double Start, double Seconds)> cuts = [];
  private readonly Queue<Transcription> heard = new();
  private string answer = "Grace";

  public AiSuggesterTests()
  {
    Plan();
    ai.Setup(a => a.TitleMode("Songs")).Returns(AiTitleMode.Beginning);
    segmenter.Setup(s => s.Cut(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<CancellationToken>()))
      .Callback<string, string, double, double, CancellationToken>((_, _, start, seconds, _) => cuts.Add((start, seconds)))
      .ReturnsAsync("part.mp3");
    segmenter.Setup(s => s.Split("part.mp3", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([("part.mp3", 0, 10)]);
    client.Setup(c => c.Transcribe(It.IsAny<AiEndpoint>(), It.IsAny<string?>(), "part.mp3", null, It.IsAny<double>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => heard.Dequeue());
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => (answer, false));
  }

  private AiSuggester Create() => new(ai.Object, transcripts.Object, client.Object, segmenter.Object);

  private void Plan(bool owned = true) => ai.Setup(a => a.Plan(recordId))
    .Returns(new AiRecordPlan(recordId, "250101", "/records/x", false, null, false, Owned: owned, Duration: TimeSpan.FromSeconds(400)));

  private void Store(string text) => transcripts.Setup(t => t.Get(recordId)).Returns(new Transcript { RecordId = recordId, RawText = text });

  private static AiConfiguration Configuration(bool transcribes = true, bool chats = true, bool enabled = true) => new()
  {
    Enabled = enabled,
    Transcription = transcribes ? new AiEndpoint("http://stt", "whisper", null) : None,
    TranscriptionLanguage = "en",
    Chat = chats ? new AiEndpoint("http://llm", "model", null) : None,
  };

  [Theory]
  [InlineData(true, true, false, "Songs", true, true)]
  [InlineData(true, false, false, "Songs", true, true)]
  [InlineData(true, false, false, "Speech", false, true)]
  [InlineData(true, true, false, "Speech", true, true)]
  [InlineData(false, true, false, "Speech", false, false)]
  [InlineData(false, true, true, "Speech", true, true)]
  [InlineData(false, false, true, "Songs", true, false)]
  [InlineData(false, false, false, "Songs", false, false)]
  public void Available_DependsOnTheNeededApis(bool transcribes, bool chats, bool transcript, string genre, bool title, bool language)
  {
    if (transcript)
    {
      Store("Amazing grace");
    }

    Assert.Equal(new AiSuggestions(title, language), Create().Available(recordId, genre, Configuration(transcribes, chats)));
  }

  [Fact]
  public void Available_OffersNothingWhenDisabledOrOwnedByAnotherInstance()
  {
    Assert.Equal(new AiSuggestions(false, false), Create().Available(recordId, "Songs", Configuration(enabled: false)));
    Plan(owned: false);
    Assert.Equal(new AiSuggestions(false, false), Create().Available(recordId, "Songs", Configuration()));
    Assert.Null(Create().Available(Guid.NewGuid(), "Songs", Configuration()));
  }

  [Fact]
  public async Task Title_TakesTheBeginningAndListensLongerAfterAPrelude()
  {
    heard.Enqueue(new Transcription());
    heard.Enqueue(new Transcription { Text = "Amazing grace, how sweet the sound that saved" });

    Assert.Equal("Amazing grace how sweet the sound that", await Create().Title(recordId, "Songs", Configuration(chats: false), CancellationToken.None));
    Assert.Equal([(0, AiSuggester.ShortPart), (0, AiSuggester.LongPart)], cuts);
  }

  [Fact]
  public async Task Title_NamesTheContentWithTheChatModel()
  {
    heard.Enqueue(new Transcription { Text = "Today we talk about grace" });

    Assert.Equal("Grace", await Create().Title(recordId, "Speech", Configuration(), CancellationToken.None));
    Assert.Equal([(0, AiSuggester.LongPart)], cuts);
  }

  [Fact]
  public async Task Title_UsesTheTranscriptWithoutListening()
  {
    Store("Amazing grace how sweet");

    Assert.Equal("Amazing grace how sweet", await Create().Title(recordId, "Songs", Configuration(), CancellationToken.None));
    Assert.Empty(cuts);
  }

  [Fact]
  public async Task Language_TakesTheDetectedLanguageWithoutLanguageHint()
  {
    heard.Enqueue(new Transcription());
    heard.Enqueue(new Transcription { Text = "Hallo", Languages = ["german"] });

    Assert.Equal("Deutsch", await Create().Language(recordId, Configuration(chats: false), CancellationToken.None));
    Assert.Equal([(0, AiSuggester.ShortPart), (200, AiSuggester.ShortPart)], cuts);
    client.Verify(c => c.Transcribe(It.IsAny<AiEndpoint>(), null, It.IsAny<string>(), null, It.IsAny<double>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
  }

  [Theory]
  [InlineData("de, ru", "Deutsch/Russisch")]
  [InlineData("The language is unknown.", null)]
  public async Task Language_AsksTheChatModelForATranscript(string languages, string? expected)
  {
    Store("Hallo");
    answer = languages;

    Assert.Equal(expected, await Create().Language(recordId, Configuration(), CancellationToken.None));
    Assert.Empty(cuts);
  }

  [Fact]
  public async Task Language_IsUnknownWithoutWords()
  {
    heard.Enqueue(new Transcription { Languages = ["en"] });
    heard.Enqueue(new Transcription { Languages = ["en"] });

    Assert.Null(await Create().Language(recordId, Configuration(), CancellationToken.None));
  }

  [Theory]
  [InlineData(-0.2, 1)]
  [InlineData(-0.9, 2)]
  public async Task Language_ListensOnUntilItIsCertain(double certainty, int expected)
  {
    segmenter.Setup(s => s.Split("part.mp3", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([("part.mp3", 0, 10), ("part.mp3", 30, 40), ("part.mp3", 60, 70)]);
    for (var index = 0; index < 3; index++)
    {
      heard.Enqueue(new Transcription { Text = "eins zwei drei vier fünf sechs sieben acht neun zehn elf zwölf", Languages = ["de"], Certainty = certainty });
    }

    Assert.Equal("Deutsch", await Create().Language(recordId, Configuration(), CancellationToken.None));
    Assert.Equal(3 - expected, heard.Count);
  }

  [Fact]
  public async Task Suggestions_HoldBackTheProcessingOfJobs()
  {
    var priority = new AiPriority();
    var background = new BackgroundAiClient(client.Object, priority);
    Task<(string, bool)> job;
    using (priority.Enter())
    {
      using (priority.Enter())
      {
        job = background.Chat(Configuration(), "system", "user", CancellationToken.None);
      }

      Assert.False(job.IsCompleted);
      client.Verify(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    Assert.Equal(("Grace", false), await job);
  }

  [Theory]
  [InlineData(true, true, true, AiTitleMode.Content, true)]
  [InlineData(true, true, false, AiTitleMode.Content, false)]
  [InlineData(true, true, false, AiTitleMode.Beginning, true)]
  [InlineData(true, false, true, AiTitleMode.Content, false)]
  [InlineData(false, true, true, AiTitleMode.Content, false)]
  public void CreatesTitle_OnlyIfTheGenreIsProcessed(bool titles, bool transcribed, bool chats, AiTitleMode mode, bool expected)
  {
    ai.Setup(a => a.Transcribes("Songs")).Returns(transcribed);
    ai.Setup(a => a.TitleMode("Songs")).Returns(mode);
    var configuration = Configuration(chats: chats);
    configuration.TitleGeneration = titles;

    Assert.Equal(expected, Create().CreatesTitle("Songs", configuration));
    Assert.False(Create().CreatesTitle("Other", configuration));
    configuration.Enabled = false;
    Assert.False(Create().CreatesTitle("Songs", configuration));
  }

  [Fact]
  public async Task Cover_ReturnsTheImageOfTheTranslatedDescription()
  {
    byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    var configuration = Configuration();
    configuration.Image = new AiEndpoint("http://images", "painter", null);
    answer = "<think>Kreuz is cross</think> A cross";
    client.Setup(c => c.GenerateImage(configuration.Image, It.Is<string>(prompt => prompt.EndsWith(": A cross")), It.IsAny<CancellationToken>())).ReturnsAsync(png);

    Assert.Equal(png, await Create().Cover("Ein Kreuz", configuration, CancellationToken.None));
  }

  [Theory]
  [InlineData("off")]
  [InlineData("error")]
  [InlineData("unreachable")]
  [InlineData("timeout")]
  [InlineData("empty")]
  [InlineData("long")]
  public async Task Cover_SendsTheOriginalDescriptionWithoutTranslation(string chat)
  {
    var configuration = Configuration(chats: chat != "off");
    configuration.Image = new AiEndpoint("http://images", "painter", null);
    answer = chat == "long" ? new string('a', 2001) : string.Empty;
    Exception? error = chat switch
    {
      "error" => new Media.Infrastructure.Exceptions.AiRequestException("500"),
      "unreachable" => new System.Net.Http.HttpRequestException(),
      "timeout" => new OperationCanceledException(),
      _ => null,
    };
    if (error != null)
    {
      client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
    }

    client.Setup(c => c.GenerateImage(It.IsAny<AiEndpoint>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]);

    await Create().Cover("Ein Kreuz", configuration, CancellationToken.None);

    client.Verify(c => c.GenerateImage(configuration.Image, AiPrompts.CoverImage("Ein Kreuz"), It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Cover_CreatesNoImageAfterTheAdminCancelled()
  {
    var configuration = Configuration();
    configuration.Image = new AiEndpoint("http://images", "painter", null);
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

    await Assert.ThrowsAsync<OperationCanceledException>(() => Create().Cover("Ein Kreuz", configuration, new CancellationToken(true)));

    client.Verify(c => c.GenerateImage(It.IsAny<AiEndpoint>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  [Fact]
  public async Task Cover_RejectsOtherImageFormats()
  {
    var configuration = Configuration();
    configuration.Image = new AiEndpoint("http://images", "painter", null);
    client.Setup(c => c.GenerateImage(It.IsAny<AiEndpoint>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("RIFF....WEBP"u8.ToArray());

    await Assert.ThrowsAsync<Media.Infrastructure.Exceptions.AiRequestException>(() => Create().Cover("A cross", configuration, CancellationToken.None));
  }
}
