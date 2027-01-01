using Media.Application.Contracts.Services.Ai;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Exceptions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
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

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Calls OpenAI compatible APIs, e.g. OpenAI, vLLM, Ollama or speaches.
/// </summary>
public class AiClient(HttpClient httpClient) : IAiClient
{
  private const int MaxErrorLength = 200;
  private const double ChatTemperature = 0.2;
  private const string ImageSize = "1024x1024";

  // the models, which reject a temperature
  private static readonly ConcurrentDictionary<(string Url, string Model), bool> FixedTemperature = new();

  public async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, double temperature, CancellationToken cancellationToken)
  {
    try
    {
      return await Transcribe(endpoint, language, filePath, prompt, temperature, withTimes: true, cancellationToken).ConfigureAwait(false);
    }
    catch (AiRequestException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
    {
      // models like gpt-4o-transcribe only answer with the text
      return await Transcribe(endpoint, language, filePath, prompt, temperature, withTimes: false, cancellationToken).ConfigureAwait(false);
    }
  }

  private async Task<Transcription> Transcribe(AiEndpoint endpoint, string? language, string filePath, string? prompt, double temperature, bool withTimes, CancellationToken cancellationToken)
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

    if (temperature > 0)
    {
      content.Add(new StringContent(temperature.ToString(CultureInfo.InvariantCulture)), "temperature");
    }

    var body = await Send(endpoint, "audio/transcriptions", content, cancellationToken).ConfigureAwait(false);
    try
    {
      var json = JsonNode.Parse(body);
      return new Transcription
      {
        Text = json?["text"]?.GetValue<string>()?.Trim() ?? throw new AiRequestException("The transcription contains no text."),
        Certainty = (json?["segments"] as JsonArray)?.Select(segment => segment?["avg_logprob"]).OfType<JsonValue>().Select(value => (double?)value.GetValue<double>()).Average(),
        Languages = [.. (json?["languages"] as JsonArray ?? []).Select(language => language?["code"]).Append(json?["language"])
          .OfType<JsonValue>()
          .Select(language => language.ToString())
          .Where(language => language.Length > 0)],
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

    var body = await SendChat(configuration.Chat, request, cancellationToken).ConfigureAwait(false);
    var choice = Parse(body)["choices"]?[0] ?? throw new AiRequestException("The chat answer contains no choice.");
    var text = choice["message"]?["content"]?.GetValue<string>() ?? string.Empty;
    return (text.WithoutThinking(), choice["finish_reason"]?.GetValue<string>() == "length");
  }

  // a low temperature keeps the structure of texts reliable; models like the reasoning models of OpenAI reject it, so they are asked without
  private async Task<string> SendChat(AiEndpoint endpoint, JsonObject request, CancellationToken cancellationToken)
  {
    var model = (endpoint.Url, endpoint.Model);
    if (!FixedTemperature.ContainsKey(model))
    {
      request["temperature"] = ChatTemperature;
      try
      {
        using var content = JsonContent.Create(request);
        return await Send(endpoint, "chat/completions", content, cancellationToken).ConfigureAwait(false);
      }
      catch (AiRequestException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
      {
        request.Remove("temperature");
      }
    }

    using var plain = JsonContent.Create(request);
    var body = await Send(endpoint, "chat/completions", plain, cancellationToken).ConfigureAwait(false);
    FixedTemperature[model] = true;
    return body;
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

  public async Task<byte[]> GenerateImage(AiEndpoint endpoint, string prompt, CancellationToken cancellationToken)
  {
    var request = new JsonObject
    {
      ["model"] = endpoint.Model,
      ["prompt"] = prompt,
      ["n"] = 1,
      ["size"] = ImageSize,
    };
    var body = await SendImage(endpoint, request, cancellationToken).ConfigureAwait(false);
    try
    {
      // a url of the answer is never requested, because it could lead to internal servers
      var data = (Parse(body) as JsonObject)?["data"] is JsonArray { Count: > 0 } images ? (images[0] as JsonObject)?["b64_json"]?.GetValue<string>() : null;
      return string.IsNullOrEmpty(data) ? throw new AiRequestException("The answer contains no image data.") : Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]);
    }
    catch (Exception e) when (e is FormatException or InvalidOperationException)
    {
      throw new AiRequestException("The answer contains no valid image data.");
    }
  }

  // many servers only return the data of the image if asked, the image models of OpenAI always do and reject the parameter
  private async Task<string> SendImage(AiEndpoint endpoint, JsonObject request, CancellationToken cancellationToken)
  {
    request["response_format"] = "b64_json";
    try
    {
      using var content = JsonContent.Create(request);
      return await Send(endpoint, "images/generations", content, cancellationToken).ConfigureAwait(false);
    }
    catch (AiRequestException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
    {
      request.Remove("response_format");
      using var plain = JsonContent.Create(request);
      return await Send(endpoint, "images/generations", plain, cancellationToken).ConfigureAwait(false);
    }
  }

  public async Task<IList<AiModel>> Models(AiEndpoint endpoint, CancellationToken cancellationToken)
  {
    var body = await Send(endpoint, "models", null, cancellationToken).ConfigureAwait(false);
    return [.. (Parse(body) is JsonObject answer && answer["data"] is JsonArray models ? models : throw new AiRequestException("The answer contains no models."))
      .OfType<JsonObject>()
      .Where(model => model["id"] is JsonValue)
      .Select(model => new AiModel(model["id"]!.ToString(), (model["task"] as JsonValue)?.ToString()))];
  }

  // sends the content or, without content, a GET request, which needs no model
  private async Task<string> Send(AiEndpoint endpoint, string path, HttpContent? content, CancellationToken cancellationToken)
  {
    if (content == null ? string.IsNullOrWhiteSpace(endpoint.Url) : !endpoint.IsConfigured)
    {
      throw new AiRequestException("The API is not configured.", permanent: true);
    }

    var url = $"{AiSettings.BaseUrl(endpoint.Url)}/v1/{path}";
    using var request = new HttpRequestMessage(content == null ? HttpMethod.Get : HttpMethod.Post, url) { Content = content };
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
