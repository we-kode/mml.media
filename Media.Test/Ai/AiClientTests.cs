using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Ai;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiClientTests
{
  private sealed class RecordingHandler(HttpStatusCode status, string answer) : HttpMessageHandler
  {
    public HttpRequestMessage? Request { get; private set; }

    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Request = request;
      Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
      return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
    }
  }

  private sealed class CallbackHandler(Func<string, (HttpStatusCode Status, string Answer)> answer) : HttpMessageHandler
  {
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var (status, body) = answer(request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
      return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
  }

  private const string ChatAnswer = """{"choices":[{"message":{"content":"<think>hmm</think>Hello"},"finish_reason":"stop"}]}""";

  private static AiConfiguration Configuration(AiReasoningMode mode = AiReasoningMode.Default) => new()
  {
    Chat = new AiEndpoint("http://llm:8000/v1/", "model", "secret"),
    ReasoningMode = mode,
    ReasoningEffort = "low",
    ReasoningEnabled = false,
  };

  [Fact]
  public async Task Chat_SendsNoLimitAndNoReasoningByDefault()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, ChatAnswer);

    var (content, truncated) = await new AiClient(new HttpClient(handler)).Chat(Configuration(), "system", "user", CancellationToken.None);

    Assert.Equal("Hello", content);
    Assert.False(truncated);
    Assert.Equal("http://llm:8000/v1/chat/completions", handler.Request!.RequestUri!.AbsoluteUri);
    Assert.Equal("Bearer secret", handler.Request.Headers.Authorization!.ToString());
    var body = JsonNode.Parse(handler.Body!)!.AsObject();
    Assert.False(body.ContainsKey("max_tokens"));
    Assert.False(body.ContainsKey("max_completion_tokens"));
    Assert.False(body.ContainsKey("reasoning_effort"));
    Assert.False(body.ContainsKey("chat_template_kwargs"));
  }

  [Fact]
  public async Task Chat_SendsTheEffortLevel()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, ChatAnswer);

    await new AiClient(new HttpClient(handler)).Chat(Configuration(AiReasoningMode.Effort), "system", "user", CancellationToken.None);

    Assert.Equal("low", JsonNode.Parse(handler.Body!)!["reasoning_effort"]!.GetValue<string>());
  }

  [Fact]
  public async Task Chat_SendsTheThinkingSwitch()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, ChatAnswer);

    await new AiClient(new HttpClient(handler)).Chat(Configuration(AiReasoningMode.Toggle), "system", "user", CancellationToken.None);

    Assert.False(JsonNode.Parse(handler.Body!)!["chat_template_kwargs"]!["enable_thinking"]!.GetValue<bool>());
  }

  [Fact]
  public async Task Chat_ReportsCutOffAnswers()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"choices":[{"message":{"content":"Half"},"finish_reason":"length"}]}""");

    var (_, truncated) = await new AiClient(new HttpClient(handler)).Chat(Configuration(), "system", "user", CancellationToken.None);

    Assert.True(truncated);
  }

  [Theory]
  [InlineData(HttpStatusCode.Unauthorized, true)]
  [InlineData(HttpStatusCode.ServiceUnavailable, false)]
  public async Task Chat_ThrowsOnErrors(HttpStatusCode status, bool permanent)
  {
    var handler = new RecordingHandler(status, "error");

    var exception = await Assert.ThrowsAsync<AiRequestException>(() => new AiClient(new HttpClient(handler)).Chat(Configuration(), "system", "user", CancellationToken.None));

    Assert.Equal(permanent, exception.Permanent);
    Assert.DoesNotContain("secret", exception.Message);
  }

  [Theory]
  [InlineData("""{"error":{"message":"model not found","type":"invalid_request_error"}}""", "404 Not Found: model not found")]
  [InlineData("""{"error":"model not found"}""", "404 Not Found: model not found")]
  [InlineData("<html>internal page</html>", "404 Not Found: http://llm:8000/v1/chat/completions")]
  public async Task Chat_PassesOnOnlyTheErrorMessageOfTheApi(string answer, string expected)
  {
    var handler = new RecordingHandler(HttpStatusCode.NotFound, answer);

    var exception = await Assert.ThrowsAsync<AiRequestException>(() => new AiClient(new HttpClient(handler)).Chat(Configuration(), "system", "user", CancellationToken.None));

    Assert.Equal(expected, exception.Message);
  }

  [Fact]
  public async Task Chat_FailsPermanentlyWithoutConfiguration()
  {
    var exception = await Assert.ThrowsAsync<AiRequestException>(() => new AiClient(new HttpClient()).Chat(new AiConfiguration(), "system", "user", CancellationToken.None));

    Assert.True(exception.Permanent);
  }

  [Fact]
  public async Task Embed_ReturnsVectorsInInputOrder()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"data":[{"index":1,"embedding":[3,4]},{"index":0,"embedding":[1,2]}]}""");

    var vectors = await new AiClient(new HttpClient(handler)).Embed(new AiEndpoint("http://e", "m", null), ["a", "b"], CancellationToken.None);

    Assert.Equal([1f, 2f], vectors[0]);
    Assert.Equal([3f, 4f], vectors[1]);
    Assert.Null(handler.Request!.Headers.Authorization);
  }

  [Fact]
  public async Task Transcribe_ReturnsTheTimesOfTheSegments()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK,
      """{"text":"Hello world","segments":[{"start":0.5,"end":1.2,"text":" Hello "},{"start":1.2,"end":2,"text":"world"},{"start":2,"end":3,"text":" "}]}""");
    var path = System.IO.Path.GetTempFileName();
    try
    {
      var result = await new AiClient(new HttpClient(handler)).Transcribe(new AiEndpoint("http://stt", "whisper", null), null, path, null, 0, CancellationToken.None);

      Assert.Equal(["Hello", "world"], result.Segments.Select(s => s.Text));
      Assert.Equal(0.5, result.Segments[0].Start);
      Assert.Equal(2, result.Segments[1].End);
    }
    finally
    {
      System.IO.File.Delete(path);
    }
  }

  [Fact]
  public async Task Transcribe_AsksForTheTextOnlyIfTheTimesAreRejected()
  {
    var calls = 0;
    var handler = new CallbackHandler(body =>
    {
      calls++;
      return body.Contains("verbose_json")
        ? (HttpStatusCode.BadRequest, """{"error":{"message":"response_format not supported"}}""")
        : (HttpStatusCode.OK, """{"text":"Hello"}""");
    });
    var path = System.IO.Path.GetTempFileName();
    try
    {
      var result = await new AiClient(new HttpClient(handler)).Transcribe(new AiEndpoint("http://stt", "gpt-4o-transcribe", null), null, path, null, 0, CancellationToken.None);

      Assert.Equal("Hello", result.Text);
      Assert.Empty(result.Segments);
      Assert.Equal(2, calls);
    }
    finally
    {
      System.IO.File.Delete(path);
    }
  }

  [Fact]
  public async Task Transcribe_SendsTheFileAndReturnsTheText()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"text":" Hello world "}""");
    var path = System.IO.Path.GetTempFileName();
    try
    {
      var result = await new AiClient(new HttpClient(handler)).Transcribe(new AiEndpoint("http://stt", "whisper", null), "de", path, "previous", 0.4, CancellationToken.None);

      Assert.Equal("Hello world", result.Text);
      Assert.Empty(result.Segments);
      Assert.Equal("http://stt/v1/audio/transcriptions", handler.Request!.RequestUri!.AbsoluteUri);
      Assert.Contains("verbose_json", handler.Body);
      Assert.Contains("name=model", handler.Body);
      Assert.Contains("name=language", handler.Body);
      Assert.Contains("name=prompt", handler.Body);
    }
    finally
    {
      System.IO.File.Delete(path);
    }
  }

  [Fact]
  public async Task Models_ListsTheModelsWithoutAConfiguredModel()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"data":[{"id":"whisper","task":"automatic-speech-recognition"},{"id":"llm"},{"name":"x"}]}""");

    var models = await new AiClient(new HttpClient(handler)).Models(new AiEndpoint("http://llm:8000/v1/", string.Empty, "secret"), CancellationToken.None);

    Assert.Equal([new AiModel("whisper", "automatic-speech-recognition"), new AiModel("llm", null)], models);
    Assert.Equal(HttpMethod.Get, handler.Request!.Method);
    Assert.Equal("http://llm:8000/v1/models", handler.Request.RequestUri!.ToString());
    Assert.Equal("secret", handler.Request.Headers.Authorization!.Parameter);
  }

  [Theory]
  [InlineData("""{"models":[]}""")]
  [InlineData("[]")]
  public async Task Models_FailsForOtherAnswers(string answer)
  {
    var client = new AiClient(new HttpClient(new RecordingHandler(HttpStatusCode.OK, answer)));

    await Assert.ThrowsAsync<AiRequestException>(() => client.Models(new AiEndpoint("http://llm", string.Empty, null), CancellationToken.None));
  }

  [Theory]
  [InlineData("""{"text":"Hallo","language":"german"}""", new[] { "german" })]
  [InlineData("""{"text":"Hallo","languages":[{"code":"de"},{"code":"ru"}]}""", new[] { "de", "ru" })]
  [InlineData("""{"text":"Hallo","language":null}""", new string[0])]
  public async Task Transcribe_ReturnsTheDetectedLanguages(string answer, string[] expected)
  {
    var file = System.IO.Path.GetTempFileName();
    try
    {
      var result = await new AiClient(new HttpClient(new RecordingHandler(HttpStatusCode.OK, answer)))
        .Transcribe(new AiEndpoint("http://stt", "whisper", null), null, file, null, 0, CancellationToken.None);

      Assert.Equal(expected, result.Languages);
    }
    finally
    {
      System.IO.File.Delete(file);
    }
  }

  [Fact]
  public async Task Chat_AsksModelsWithoutTemperatureAgainAndRemembersThem()
  {
    var temperatures = new List<bool>();
    var client = new AiClient(new HttpClient(new CallbackHandler(body =>
    {
      var sent = body.Contains("\"temperature\"");
      temperatures.Add(sent);
      return sent ? (HttpStatusCode.BadRequest, """{"error":{"message":"Unsupported value: temperature"}}""") : (HttpStatusCode.OK, ChatAnswer);
    })));
    var configuration = Configuration();
    configuration.Chat = new AiEndpoint("http://llm", "fixed-temperature", null);

    await client.Chat(configuration, "system", "user", CancellationToken.None);
    await client.Chat(configuration, "system", "user", CancellationToken.None);

    Assert.Equal([true, false, false], temperatures);
  }

  private static readonly AiEndpoint ImageApi = new("http://images:8000/v1", "painter", "secret");

  [Fact]
  public async Task GenerateImage_ReturnsTheImageData()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"data":[{"b64_json":"AQID"}]}""");

    var image = await new AiClient(new HttpClient(handler)).GenerateImage(ImageApi, "A cross", CancellationToken.None);

    Assert.Equal([1, 2, 3], image);
    Assert.Equal("http://images:8000/v1/images/generations", handler.Request!.RequestUri!.AbsoluteUri);
    var body = JsonNode.Parse(handler.Body!)!;
    Assert.Equal("painter", body["model"]!.ToString());
    Assert.Equal("A cross", body["prompt"]!.ToString());
    Assert.Equal("b64_json", body["response_format"]!.ToString());
  }

  [Fact]
  public async Task GenerateImage_OmitsTheResponseFormatIfItIsRejected()
  {
    var requests = 0;
    var handler = new CallbackHandler(body =>
    {
      requests++;
      return body.Contains("response_format") ? (HttpStatusCode.BadRequest, """{"error":{"message":"Unknown parameter"}}""") : (HttpStatusCode.OK, """{"data":[{"b64_json":"AQID"}]}""");
    });

    Assert.Equal([1, 2, 3], await new AiClient(new HttpClient(handler)).GenerateImage(ImageApi, "A cross", CancellationToken.None));
    Assert.Equal(2, requests);
  }

  [Theory]
  [InlineData("""{"data":[{"url":"http://internal/image.png"}]}""")]
  [InlineData("""{"data":[{"b64_json":"no base64!"}]}""")]
  [InlineData("""{"data":[]}""")]
  [InlineData("[]")]
  public async Task GenerateImage_RejectsAnswersWithoutImageData(string answer)
  {
    var requests = 0;
    var handler = new CallbackHandler(_ =>
    {
      requests++;
      return (HttpStatusCode.OK, answer);
    });

    await Assert.ThrowsAsync<AiRequestException>(() => new AiClient(new HttpClient(handler)).GenerateImage(ImageApi, "A cross", CancellationToken.None));
    Assert.Equal(1, requests);
  }
}
