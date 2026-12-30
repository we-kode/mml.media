using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Suggests titles and languages from the transcript of a record or, without transcript, from a part of its audio.
/// </summary>
public class AiSuggester(
  IAiRepository aiRepository,
  ITranscriptRepository transcriptRepository,
  IAiClient client,
  IAudioSegmenter segmenter,
  AiPriority? priority = null) : IAiSuggester
{
  /// <summary>Seconds of the audio transcribed to detect the language or the beginning of the text.</summary>
  public const double ShortPart = 90;

  /// <summary>Seconds of the audio transcribed to name its topic.</summary>
  public const double LongPart = 600;

  /// <summary>Words, after which the rest of the audio is not transcribed to name its topic.</summary>
  public const int TopicWords = 500;

  private const int LanguageWords = 12;
  private const double LanguageCertainty = -0.5;
  private const int LanguageTokens = 1500;
  private const int MaxImageDescription = 2000;
  private static readonly TimeSpan ImageDescriptionTimeout = TimeSpan.FromMinutes(1);

  public AiSuggestions? Available(Guid recordId, string? genre, AiConfiguration configuration)
  {
    if (aiRepository.Plan(recordId) is not { } plan)
    {
      return null;
    }

    if (!configuration.Enabled || !plan.Owned)
    {
      return new AiSuggestions(false, false);
    }

    var transcribes = configuration.Transcription.IsConfigured;
    var chats = configuration.Chat.IsConfigured;
    var hasText = transcribes || Stored(recordId) != null;
    return new AiSuggestions(hasText && (chats || aiRepository.TitleMode(genre) == AiTitleMode.Beginning), transcribes || (hasText && chats));
  }

  public bool CreatesTitle(string? genre, AiConfiguration configuration) =>
    configuration is { Enabled: true, TitleGeneration: true, Transcription.IsConfigured: true }
      && aiRepository.Transcribes(genre)
      && (configuration.Chat.IsConfigured || aiRepository.TitleMode(genre) == AiTitleMode.Beginning);

  public async Task<string?> Title(Guid recordId, string? genre, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    using var first = priority?.Enter();
    var beginning = aiRepository.TitleMode(genre) == AiTitleMode.Beginning;
    var transcript = Stored(recordId);
    if (transcript == null)
    {
      // a long prelude delays the first words, so a longer part follows
      var heard = beginning ? await Listen(recordId, configuration, plan => plan.Language.ToTranscriptionLanguage() ?? configuration.TranscriptionLanguage, _ => 0, ShortPart, HasTitle, cancellationToken).ConfigureAwait(false) : null;
      heard ??= await Listen(recordId, configuration, plan => plan.Language.ToTranscriptionLanguage() ?? configuration.TranscriptionLanguage, _ => 0, LongPart, beginning ? HasTitle : HasTopic, cancellationToken).ConfigureAwait(false);
      if (heard == null)
      {
        return null;
      }

      transcript = new Transcript { RawText = heard.Text, Segments = heard.Segments };
    }

    return beginning
      ? transcript.SpokenText().ToBeginningTitle()
      : await client.GenerateTitle(configuration, transcript.Text.Sample(AiProcessor.Budget(configuration, AiPrompts.Title) / 2), cancellationToken).ConfigureAwait(false);
  }

  public async Task<string?> Language(Guid recordId, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    using var first = priority?.Enter();
    if (configuration.Chat.IsConfigured && Stored(recordId) is { } stored)
    {
      return await Detect(stored.SpokenText(), configuration, cancellationToken).ConfigureAwait(false);
    }

    var heard = await Listen(recordId, configuration, _ => null, _ => 0, ShortPart, HasLanguage, cancellationToken).ConfigureAwait(false)
      ?? await Listen(recordId, configuration, _ => null, duration => duration / 2, ShortPart, HasLanguage, cancellationToken).ConfigureAwait(false);
    return heard == null ? null
      : heard.Languages.ToDetectedLanguageNames()
        ?? (configuration.Chat.IsConfigured ? await Detect(heard.Text, configuration, cancellationToken).ConfigureAwait(false) : null);
  }

  public async Task<byte[]> Cover(string description, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    using var first = priority?.Enter();
    var prompt = AiPrompts.CoverImage(await ImageDescription(description, configuration, cancellationToken).ConfigureAwait(false));
    var image = await client.GenerateImage(configuration.Image, prompt, cancellationToken).ConfigureAwait(false);
    return image.ToContentType() == null ? throw new AiRequestException("The image is neither a JPEG nor a PNG image.") : image;
  }

  // image models understand English best; without an answer of the chat model they get the description as it is
  private async Task<string> ImageDescription(string description, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    if (!configuration.Chat.IsConfigured)
    {
      return description;
    }

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(ImageDescriptionTimeout);
    try
    {
      var answer = (await client.Complete(configuration, AiPrompts.CoverDescription, description, timeout.Token).ConfigureAwait(false)).WithoutThinking().Trim();
      return answer.Length is > 0 and <= MaxImageDescription ? answer : description;
    }
    catch (Exception e) when (e is AiRequestException or HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
    {
      return description;
    }
  }

  private static bool HasTitle(IReadOnlyList<Transcription> heard) => heard.Sum(part => part.Text.WordCount()) > TranscriptTextExtensions.MaxTitleWords;

  private static bool HasTopic(IReadOnlyList<Transcription> heard) => heard.Sum(part => part.Text.WordCount()) >= TopicWords;

  // one certain part is enough, otherwise two parts must be in the same language
  private static bool HasLanguage(IReadOnlyList<Transcription> heard) => heard
    .Where(part => part.Languages.Count > 0 && part.Text.WordCount() >= LanguageWords)
    .GroupBy(part => part.Languages[0])
    .Any(parts => parts.Count() > 1 || parts.First().Certainty > LanguageCertainty);

  private Transcript? Stored(Guid recordId) => transcriptRepository.Get(recordId) is { } transcript && transcript.Text.WordCount() > 0 ? transcript : null;

  // transcribes a part of the audio, returns null if it contains no words
  private async Task<Transcription?> Listen(Guid recordId, AiConfiguration configuration, Func<AiRecordPlan, string?> language, Func<double, double> start, double seconds,
    Func<IReadOnlyList<Transcription>, bool> isEnough, CancellationToken cancellationToken)
  {
    if (aiRepository.Plan(recordId) is not { } plan)
    {
      return null;
    }

    var folder = Path.Combine(Path.GetTempPath(), "mml-ai", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    try
    {
      var path = await segmenter.Cut(plan.FilePath, folder, start(plan.Duration.TotalSeconds), seconds, cancellationToken).ConfigureAwait(false);
      var heard = await new AiTranscriber(client, segmenter).Transcribe(configuration.Transcription, language(plan), path, folder, null, cancellationToken, isEnough).ConfigureAwait(false);
      return heard.Text.WordCount() == 0 ? null : heard;
    }
    finally
    {
      Directory.Delete(folder, recursive: true);
    }
  }

  private async Task<string?> Detect(string text, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    var tokens = Math.Min(LanguageTokens, AiProcessor.Budget(configuration, AiPrompts.Language) / 2);
    var answer = await client.Complete(configuration, AiPrompts.Language, text.Sample(tokens), cancellationToken).ConfigureAwait(false);
    return answer.Split([',', '/', ';', '\n']).Select(language => language.Trim(' ', '.', '"')).ToDetectedLanguageNames();
  }
}
