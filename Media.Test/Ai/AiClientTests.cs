using Media.Application.Models.Ai;
using Media.Application.Types;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services;
using System;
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
  public async Task Transcribe_SendsTheFileAndReturnsTheText()
  {
    var handler = new RecordingHandler(HttpStatusCode.OK, """{"text":" Hello world "}""");
    var path = System.IO.Path.GetTempFileName();
    try
    {
      var text = await new AiClient(new HttpClient(handler)).Transcribe(new AiEndpoint("http://stt", "whisper", null), "de", path, "previous", CancellationToken.None);

      Assert.Equal("Hello world", text);
      Assert.Equal("http://stt/v1/audio/transcriptions", handler.Request!.RequestUri!.AbsoluteUri);
      Assert.Contains("name=model", handler.Body);
      Assert.Contains("name=language", handler.Body);
      Assert.Contains("name=prompt", handler.Body);
    }
    finally
    {
      System.IO.File.Delete(path);
    }
  }
}
