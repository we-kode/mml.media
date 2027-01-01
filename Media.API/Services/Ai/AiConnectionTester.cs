using Media.API.Contracts.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Ai;

/// <summary>
/// Tests the connections to the AI APIs and loads their models, also with settings which are not saved yet.
/// </summary>
public class AiConnectionTester(AiSettingsService settings, IAiClient client)
{
  private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

  // servers often load the image model with the first request
  private static readonly TimeSpan ImageTestTimeout = TimeSpan.FromMinutes(5);

  private static readonly TimeSpan ModelsTimeout = TimeSpan.FromSeconds(15);

  // tasks of models as stated by speaches; most servers, e.g. OpenAI, vLLM, LM Studio or Ollama, state none, so all their models are offered
  private const string TranscriptionTask = "automatic-speech-recognition";
  private const string SpeechTask = "text-to-speech";

  /// <summary>
  /// Sends a small request to the transcription, chat, embedding or image API. The passed settings are used instead of the stored
  /// ones, so they can be tested before saving; a key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The validated settings to test or null to test the stored settings.</param>
  /// <returns>The result or null if the API is unknown.</returns>
  public async Task<AiTestResponse?> Test(string api, AiSettingsRequest? request)
  {
    var configuration = settings.With(request);
    using var timeout = new CancellationTokenSource(api == "image" ? ImageTestTimeout : TestTimeout);
    try
    {
      switch (api)
      {
        case "transcription":
          var path = Path.Combine(Path.GetTempPath(), $"mml-ai-test-{Guid.NewGuid():N}.wav");
          await File.WriteAllBytesAsync(path, SilentWave(), timeout.Token).ConfigureAwait(false);
          try
          {
            await client.Transcribe(configuration.Transcription, configuration.TranscriptionLanguage, path, null, 0, timeout.Token).ConfigureAwait(false);
          }
          finally
          {
            File.Delete(path);
          }

          break;
        case "chat":
          await client.Chat(configuration, "Answer with OK.", "Test", timeout.Token).ConfigureAwait(false);
          break;
        case "embedding":
          await client.Embed(configuration.Embedding, ["Test"], timeout.Token).ConfigureAwait(false);
          break;
        case "image":
          await client.GenerateImage(configuration.Image, "A blue circle", timeout.Token).ConfigureAwait(false);
          break;
        default:
          return null;
      }

      return new AiTestResponse { Success = true };
    }
    catch (Exception e) when (AiRequestErrors.IsRequestError(e))
    {
      return new AiTestResponse { Success = false, Message = AiRequestErrors.ErrorMessage(e), StatusCode = (e as AiRequestException)?.StatusCode };
    }
  }

  /// <summary>
  /// Loads the models of the transcription, chat, embedding or image API with the passed settings. Models, which the API states to be of
  /// another kind, are left out.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The validated settings to use.</param>
  /// <returns>The models or null if the API is unknown.</returns>
  public async Task<AiModelsResponse?> Models(string api, AiSettingsRequest request)
  {
    var configuration = settings.With(request);
    var endpoint = api switch
    {
      "transcription" => configuration.Transcription,
      "chat" => configuration.Chat,
      "embedding" => configuration.Embedding,
      "image" => configuration.Image,
      _ => null,
    };
    if (endpoint == null)
    {
      return null;
    }

    using var timeout = new CancellationTokenSource(ModelsTimeout);
    try
    {
      var models = await client.Models(endpoint, timeout.Token).ConfigureAwait(false);
      var transcribes = api == "transcription";
      var statesTranscription = models.Any(model => model.Task == TranscriptionTask);
      return new AiModelsResponse
      {
        Success = true,
        Models = [.. models
          .Where(model => model.Task != SpeechTask && (transcribes || model.Task != TranscriptionTask))
          .Where(model => !transcribes || model.Task == null || model.Task == TranscriptionTask || !statesTranscription)
          .Select(model => model.Id)
          .Distinct()
          .Order(StringComparer.OrdinalIgnoreCase)],
      };
    }
    catch (Exception e) when (AiRequestErrors.IsRequestError(e))
    {
      return new AiModelsResponse { Success = false, Message = AiRequestErrors.ErrorMessage(e) };
    }
  }

  // one second of silence as 16 kHz mono wave
  private static byte[] SilentWave()
  {
    const int sampleRate = 16000;
    const int dataLength = sampleRate * 2;
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write("RIFF"u8);
    writer.Write(36 + dataLength);
    writer.Write("WAVEfmt "u8);
    writer.Write(16);
    writer.Write((short)1);
    writer.Write((short)1);
    writer.Write(sampleRate);
    writer.Write(sampleRate * 2);
    writer.Write((short)2);
    writer.Write((short)16);
    writer.Write("data"u8);
    writer.Write(dataLength);
    writer.Write(new byte[dataLength]);
    writer.Flush();
    return stream.ToArray();
  }
}
