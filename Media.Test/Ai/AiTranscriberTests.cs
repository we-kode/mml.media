using Media.Application.Contracts.IO;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Ai;
using Moq;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiTranscriberTests
{
  private static readonly AiEndpoint Endpoint = new("http://stt", "whisper", null);
  private static readonly string Loop = string.Join(' ', Enumerable.Repeat("Du kannst nicht eine Stunde halten", 9));
  private readonly Mock<IAiClient> client = new();
  private readonly Mock<IAudioSegmenter> segmenter = new();
  private readonly List<(string Path, string? Language, string? Prompt, double Temperature)> requests = [];

  private void Answer(string path, string? language, double temperature, string text, string detected = "de", double certainty = -0.2) =>
    client.Setup(c => c.Transcribe(Endpoint, language, path, It.IsAny<string?>(), temperature, It.IsAny<CancellationToken>()))
      .Callback((AiEndpoint _, string? l, string p, string? prompt, double t, CancellationToken _) => requests.Add((p, l, prompt, t)))
      .ReturnsAsync(() => new Transcription
      {
        Text = text,
        Languages = [detected],
        Certainty = certainty,
        Segments = [new() { Start = 1, End = 2, Text = text }],
      });

  private Task<Transcription> Transcribe(string? language = null, params string[] parts)
  {
    segmenter.Setup(s => s.Split("song", "folder", It.IsAny<CancellationToken>())).ReturnsAsync([.. parts.Select((path, index) => (path, index * 30d, (index * 30d) + 10))]);
    return new AiTranscriber(client.Object, segmenter.Object).Transcribe(Endpoint, language, "song", "folder", null, CancellationToken.None);
  }

  [Fact]
  public async Task Transcribe_KeepsThePartsIndependentAndJoinsTheirTimes()
  {
    Answer("a", "de", 0, "Erste Zeile");
    Answer("b", "de", 0, "Untertitelung des ZDF, 2020");
    Answer("c", "de", 0, "Zweite Zeile");

    var result = await Transcribe("de", "a", "b", "c");

    Assert.Equal("Erste Zeile Zweite Zeile", result.Text);
    Assert.Equal([1, 61], result.Segments.Select(s => s.Start));
    Assert.All(requests, request => Assert.Null(request.Prompt));
  }

  [Fact]
  public async Task Transcribe_LimitsTimesToTheEndOfThePart()
  {
    client.Setup(c => c.Transcribe(Endpoint, "de", "a", null, 0, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new Transcription { Text = "Erste Zeile", Segments = [new() { Start = 1, End = 40, Text = "Erste Zeile" }] });

    Assert.Equal(10, Assert.Single((await Transcribe("de", "a")).Segments).End);
  }

  [Fact]
  public async Task Transcribe_TriesAPartTheModelGotStuckInAgain()
  {
    Answer("a", "de", 0, Loop);
    Answer("a", "de", 0.4, "Du kannst nicht eine Stunde halten");

    Assert.Equal("Du kannst nicht eine Stunde halten", (await Transcribe("de", "a")).Text);
    Assert.Equal([0, 0.4], requests.Select(r => r.Temperature));
  }

  [Fact]
  public async Task Transcribe_RepeatsPartsInAWrongLanguageInTheMainOne()
  {
    Answer("a", null, 0, "Eine lange erste Zeile");
    Answer("b", null, 0, "Gloria", "la", certainty: -0.9);
    Answer("c", null, 0, "Слава", "ru", certainty: -0.1);
    Answer("b", "de", 0, "Glorreich", certainty: -0.3);
    Answer("c", "de", 0, "Slawa", certainty: -0.8);

    var result = await Transcribe(null, "a", "b", "c");

    Assert.Equal("Eine lange erste Zeile Glorreich Слава", result.Text);
    Assert.Equal(["de", "ru"], result.Languages);
  }

  [Fact]
  public async Task Transcribe_ReturnsNoTextForMusic()
  {
    foreach (var temperature in new[] { 0, 0.4, 0.8 })
    {
      Answer("a", null, temperature, "♪");
    }

    var result = await Transcribe(null, "a");

    Assert.Empty(result.Text);
    Assert.Empty(result.Languages);
  }

  [Fact]
  public async Task Transcribe_StopsWhenEnoughIsHeard()
  {
    Answer("a", "de", 0, "Erste Zeile");
    segmenter.Setup(s => s.Split("song", "folder", It.IsAny<CancellationToken>())).ReturnsAsync([("a", 0, 10), ("b", 30, 40)]);

    var result = await new AiTranscriber(client.Object, segmenter.Object)
      .Transcribe(Endpoint, "de", "song", "folder", null, CancellationToken.None, heard => heard.Count == 1);

    Assert.Equal("Erste Zeile", result.Text);
    Assert.Single(requests);
  }

  [Theory]
  [InlineData(2, false)]
  [InlineData(AiTranscriber.MaxRejections, true)]
  public async Task Transcribe_WaitsWhileTheProviderLimitsTheRequests(int rejections, bool fails)
  {
    var delays = new List<double>();
    var count = 0;
    segmenter.Setup(s => s.Split("song", "folder", It.IsAny<CancellationToken>())).ReturnsAsync([("a", 0, 10)]);
    client.Setup(c => c.Transcribe(Endpoint, "de", "a", null, 0, It.IsAny<CancellationToken>()))
      .ReturnsAsync(() => count++ < rejections ? throw new AiRequestException("429", statusCode: 429) : new Transcription { Text = "Zeile" });
    var transcriber = new AiTranscriber(client.Object, segmenter.Object, (time, _) =>
    {
      delays.Add(time.TotalSeconds);
      return Task.CompletedTask;
    });
    Task<Transcription> Run() => transcriber.Transcribe(Endpoint, "de", "song", "folder", null, CancellationToken.None);

    if (fails)
    {
      await Assert.ThrowsAsync<AiRequestException>(Run);
    }
    else
    {
      Assert.Equal("Zeile", (await Run()).Text);
      Assert.Equal([10, 20], delays);
    }
  }

  [Theory]
  [InlineData("Neuer Satz mit fünf Wörtern", -0.2, "Anfang Neuer Satz mit fünf Wörtern Ende")]
  [InlineData("Neuer Satz mit fünf Wörtern", -0.9, "Anfang Ende")]
  [InlineData("", -0.2, "Anfang Ende")]
  public async Task Transcribe_HearsSkippedWordsWhenThePartIsCutAtTheGap(string skipped, double certainty, string expected)
  {
    client.Setup(c => c.Transcribe(Endpoint, "de", "a", null, 0, It.IsAny<CancellationToken>())).ReturnsAsync(new Transcription
    {
      Text = "Anfang Ende",
      Certainty = -0.1,
      Segments = [new() { Start = 0, End = 4, Text = "Anfang" }, new() { Start = 25, End = 28, Text = "Ende" }],
    });
    Answer("half1", "de", 0, "Anfang");
    Answer("half2", "de", 0, $"{skipped} Ende".Trim(), certainty: certainty);
    segmenter.Setup(s => s.Split("song", "folder", It.IsAny<CancellationToken>())).ReturnsAsync([("a", 60, 89)]);
    segmenter.Setup(s => s.Cut("a", "folder", 0, 4.5, It.IsAny<CancellationToken>())).ReturnsAsync("half1");
    segmenter.Setup(s => s.Cut("a", "folder", 4.5, 24.5, It.IsAny<CancellationToken>())).ReturnsAsync("half2");

    var result = await new AiTranscriber(client.Object, segmenter.Object).Transcribe(Endpoint, "de", "song", "folder", null, CancellationToken.None);

    Assert.Equal(expected, result.Text);
    Assert.Equal(expected == "Anfang Ende" ? 85 : 65.5, result.Segments[^1].Start);
  }
}
