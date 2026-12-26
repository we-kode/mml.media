using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types;
using Media.Infrastructure.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services;

/// <summary>
/// Calls OpenAI compatible APIs, e.g. OpenAI, vLLM, Ollama or speaches.
/// </summary>
public class AiClient(HttpClient httpClient) : IAiClient
{
  private const int MaxErrorLength = 200;

  public async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, CancellationToken cancellationToken)
  {
    try
    {
      return await Transcribe(endpoint, language, filePath, prompt, withTimes: true, cancellationToken).ConfigureAwait(false);
    }
    catch (AiRequestException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
    {
      // models like gpt-4o-transcribe only answer with the text
      return await Transcribe(endpoint, language, filePath, prompt, withTimes: false, cancellationToken).ConfigureAwait(false);
    }
  }

  private async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, bool withTimes, CancellationToken cancellationToken)
  {
    using var content = new MultipartFormDataContent();
    await using var file = File.OpenRead(filePath);
    var fileContent = new StreamContent(file);
    fileContent.Headers.ContentType = new MediaTypeHeaderValue(filePath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "audio/wav" : "audio/mpeg");
    content.Add(fileContent, "file", Path.GetFileName(filePath));
    content.Add(new StringContent(endpoint.Model), "model");
    content.Add(new StringContent(withTimes ? "verbose_json" : "json"), "response_format");
    if (withTimes)
    {
      content.Add(new StringContent("segment"), "timestamp_granularities[]");
    }

    if (!string.IsNullOrEmpty(language))
    {
      content.Add(new StringContent(language), "language");
    }

    if (!string.IsNullOrWhiteSpace(prompt))
    {
      content.Add(new StringContent(prompt), "prompt");
    }

    var body = await Send(endpoint, "audio/transcriptions", content, cancellationToken).ConfigureAwait(false);
    try
    {
      var json = JsonNode.Parse(body);
      return new Transcription
      {
        Text = json?["text"]?.GetValue<string>()?.Trim() ?? throw new AiRequestException("The transcription contains no text."),
        Segments = [.. (json?["segments"] as JsonArray ?? [])
          .Select(segment => new TranscriptSegment
          {
            Start = segment?["start"]?.GetValue<double>() ?? 0,
            End = segment?["end"]?.GetValue<double>() ?? 0,
            Text = segment?["text"]?.GetValue<string>()?.Trim() ?? string.Empty,
          })
          .Where(segment => segment.Text.Length > 0 && segment.End >= segment.Start)],
      };
    }
    catch (JsonException)
    {
      // some servers answer with plain text despite the requested format
      return new Transcription { Text = body.Trim() };
    }
  }

  public async Task<(string Content, bool Truncated)> Chat(AiConfiguration configuration, string system, string user, CancellationToken cancellationToken)
  {
    var request = new JsonObject
    {
      ["model"] = configuration.Chat.Model,
      ["messages"] = new JsonArray(
        new JsonObject { ["role"] = "system", ["content"] = system },
        new JsonObject { ["role"] = "user", ["content"] = user }),
    };
    if (configuration.ReasoningMode == AiReasoningMode.Effort)
    {
      request["reasoning_effort"] = configuration.ReasoningEffort;
    }
    else if (configuration.ReasoningMode == AiReasoningMode.Toggle)
    {
      request["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = configuration.ReasoningEnabled };
    }

    using var content = JsonContent.Create(request);
    var body = await Send(configuration.Chat, "chat/completions", content, cancellationToken).ConfigureAwait(false);
    var choice = Parse(body)["choices"]?[0] ?? throw new AiRequestException("The chat answer contains no choice.");
    var text = choice["message"]?["content"]?.GetValue<string>() ?? string.Empty;
    return (text.WithoutThinking(), choice["finish_reason"]?.GetValue<string>() == "length");
  }

  public async Task<IList<float[]>> Embed(AiEndpoint endpoint, IList<string> texts, CancellationToken cancellationToken)
  {
    var request = new JsonObject
    {
      ["model"] = endpoint.Model,
      ["input"] = new JsonArray([.. texts.Select(t => JsonValue.Create(t))]),
    };
    using var content = JsonContent.Create(request);
    var body = await Send(endpoint, "embeddings", content, cancellationToken).ConfigureAwait(false);
    var data = Parse(body)["data"]?.AsArray() ?? throw new AiRequestException("The embedding answer contains no data.");
    var vectors = data
      .OrderBy(item => item?["index"]?.GetValue<int>() ?? 0)
      .Select(item => item?["embedding"]?.AsArray().Select(v => v!.GetValue<float>()).ToArray() ?? [])
      .ToList();
    if (vectors.Count != texts.Count || vectors.Any(v => v.Length == 0))
    {
      throw new AiRequestException("The embedding answer does not match the request.");
    }

    return vectors;
  }

  private async Task<string> Send(AiEndpoint endpoint, string path, HttpContent content, CancellationToken cancellationToken)
  {
    if (!endpoint.IsConfigured)
    {
      throw new AiRequestException("The API is not configured.", permanent: true);
    }

    var url = $"{AiSettings.BaseUrl(endpoint.Url)}/v1/{path}";
    using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
    if (!string.IsNullOrEmpty(endpoint.Key))
    {
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Key);
    }

    using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    if (!response.IsSuccessStatusCode)
    {
      // a wrong path is the usual reason of 404 and 405, so the called URL, which holds no credentials, is named
      var detail = ErrorMessage(body) ?? (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed ? url : null);
      throw new AiRequestException(
        $"{(int)response.StatusCode} {response.ReasonPhrase}{(detail == null ? string.Empty : $": {detail}")}",
        permanent: response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
        statusCode: (int)response.StatusCode);
    }

    return body;
  }

  // only the message of an error in the format of the OpenAI API is passed on, never other content of the answer
  private static string? ErrorMessage(string body)
  {
    try
    {
      var error = JsonNode.Parse(body)?["error"];
      var message = (error is JsonValue ? error : error?["message"])?.GetValue<string>();
      return message == null ? null : message.Length > MaxErrorLength ? message[..MaxErrorLength] : message;
    }
    catch (Exception e) when (e is JsonException or InvalidOperationException)
    {
      return null;
    }
  }

  private static JsonNode Parse(string body)
  {
    try
    {
      return JsonNode.Parse(body) ?? throw new AiRequestException("The answer is empty.");
    }
    catch (JsonException)
    {
      throw new AiRequestException("The answer is no valid JSON.");
    }
  }
}
