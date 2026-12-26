using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Application.Types;
using Media.Infrastructure.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services;

/// <summary>
/// Transcribes records, prepares the transcripts, generates titles and embeds the transcripts.
/// Long transcripts are processed in parts with an outline of the whole recording, so one song or speech stays one work and gets one title.
/// Answers are never limited: an answer cut off by the context window, or a formatted answer which left out or repeated content, is discarded
/// and its part is processed again in smaller parts.
/// </summary>
public class AiProcessor(
  IAiRepository aiRepository,
  ITranscriptRepository transcriptRepository,
  IRecordService recordService,
  IAiClient client,
  IAudioSegmenter segmenter,
  IVectorStore vectorStore) : IAiProcessor
{
  /// <summary>Words of the previous text passed on to keep the context between parts.</summary>
  public const int TailWords = 150;

  /// <summary>Smallest part in estimated tokens, below which a part is not split further.</summary>
  public const int MinChunkTokens = 200;

  /// <summary>Share of the words of a part, which a formatted answer must at least contain. Shorter answers left out content.</summary>
  public const double MinCompleteness = 0.8;

  /// <summary>Share of the words of a part, which a formatted answer may at most contain besides section labels. Longer answers repeat content.</summary>
  public const double MaxCompleteness = 1.15;

  /// <summary>Words a formatted answer may at most contain for section labels in addition to <see cref="MaxCompleteness"/>, at most a fifth of the part.</summary>
  public const int LabelWords = 20;

  /// <summary>Words a formatted answer may always contain for section labels, also for short parts.</summary>
  public const int MinLabelWords = 4;

  /// <summary>Estimated tokens of an embedded chunk.</summary>
  public const int EmbeddingChunkTokens = 400;

  private const int SafetyTokens = 256;
  private const int OutlineTokens = 600;
  private const int EmbeddingBatch = 16;

  public async Task Process(AiJob job, AiConfiguration configuration, bool singleStep, IProgress<double>? progress, CancellationToken cancellationToken)
  {
    Action<double>? report = progress == null ? null : progress.Report;
    var plan = aiRepository.Plan(job.RecordId);
    if (plan == null)
    {
      aiRepository.Remove(job.RecordId);
      return;
    }

    var transcript = transcriptRepository.Get(job.RecordId);
    if (transcript?.EditedAt != null && !job.Force && job.Step < AiJobStep.Embed)
    {
      job.Step = AiJobStep.Embed;
    }

    if (job.Step == AiJobStep.Transcribe)
    {
      var (rawText, timedSegments) = await Transcribe(plan.FilePath, configuration, report, cancellationToken).ConfigureAwait(false);
      transcript = new Transcript { RecordId = job.RecordId, RawText = rawText, Segments = timedSegments };
      Advance(job, transcriptRepository.Save(transcript, edited: false, job.Force) ? AiJobStep.Prepare : AiJobStep.Embed, report);
      if (singleStep)
      {
        return;
      }

      transcript = transcriptRepository.Get(job.RecordId);
    }

    if (transcript == null)
    {
      aiRepository.Remove(job.RecordId);
      return;
    }

    if (job.Step == AiJobStep.Prepare)
    {
      if (plan.Prompt != null)
      {
        transcript.PreparedText = await Prepare(transcript.RawText, plan.Prompt, job, configuration, report, cancellationToken).ConfigureAwait(false);
        transcript.Prompt = plan.Prompt.Name;
        if (!transcriptRepository.Save(transcript, edited: false, job.Force))
        {
          job.Step = AiJobStep.Embed;
        }

        transcript = transcriptRepository.Get(job.RecordId) ?? transcript;
      }
      else if (transcript.PreparedText != null)
      {
        // the genre is only transcribed now, so an earlier preparation is removed
        transcript.PreparedText = null;
        transcript.Prompt = null;
        if (!transcriptRepository.Save(transcript, edited: false, job.Force))
        {
          job.Step = AiJobStep.Embed;
        }

        transcript = transcriptRepository.Get(job.RecordId) ?? transcript;
      }

      Advance(job, job.Step == AiJobStep.Embed ? AiJobStep.Embed : AiJobStep.Title, report);
      if (singleStep)
      {
        return;
      }
    }

    if (job.Step == AiJobStep.Title)
    {
      if (configuration.TitleGeneration && plan.GenerateTitle && configuration.Chat.IsConfigured
        && await GenerateTitle(transcript.Text, job, configuration, cancellationToken).ConfigureAwait(false) is { } title)
      {
        await recordService.ApplyGeneratedTitle(job.RecordId, title).ConfigureAwait(false);
      }

      Advance(job, AiJobStep.Embed, report);
      if (singleStep)
      {
        return;
      }
    }

    transcript = transcriptRepository.Get(job.RecordId) ?? transcript;
    if (vectorStore.IsAvailable && configuration.Embedding.IsConfigured)
    {
      await Embed(job.RecordId, transcript.Text, configuration.Embedding, report, cancellationToken).ConfigureAwait(false);
    }

    aiRepository.Remove(job.RecordId);
  }

  /// <summary>
  /// Returns the estimated tokens available for the input and the answer of one chat request with the system prompt.
  /// A part of the context is reserved for the reasoning of the model.
  /// </summary>
  /// <param name="configuration">The settings.</param>
  /// <param name="system">The system prompt.</param>
  public static int Budget(AiConfiguration configuration, string system)
  {
    var reasoning = configuration.ReasoningMode switch
    {
      AiReasoningMode.Effort when configuration.ReasoningEffort != "none" => configuration.ContextTokens / 4,
      AiReasoningMode.Toggle when configuration.ReasoningEnabled => configuration.ContextTokens / 4,
      AiReasoningMode.Default => configuration.ContextTokens / 8,
      _ => 0,
    };
    return configuration.ContextTokens - reasoning - system.EstimateTokens() - SafetyTokens;
  }

  private void Advance(AiJob job, AiJobStep step, Action<double>? report)
  {
    job.Step = step;
    aiRepository.Update(job);
    report?.Invoke(0);
  }

  // reports the progress of a part of a step, which covers the range from start to end of the step
  private static Action<double>? Part(Action<double>? report, double start, double end) =>
    report == null ? null : value => report(start + ((end - start) * value));

  // transcribes the audio in parts and returns the text with the times of its parts in the whole audio
  private async Task<(string Text, List<TranscriptSegment> Segments)> Transcribe(string filePath, AiConfiguration configuration, Action<double>? report, CancellationToken cancellationToken)
  {
    var folder = Path.Combine(Path.GetTempPath(), "mml-ai", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    try
    {
      var text = string.Empty;
      var timed = new List<TranscriptSegment>();
      var segments = await segmenter.Split(filePath, folder, cancellationToken).ConfigureAwait(false);
      report?.Invoke(0.05);
      for (var index = 0; index < segments.Count; index++)
      {
        var (path, start, overlaps) = segments[index];
        var result = await client.Transcribe(configuration.Transcription, configuration.TranscriptionLanguage, path,
          text.Length > 0 ? text.Tail(TailWords) : null, cancellationToken).ConfigureAwait(false);
        var part = overlaps ? TranscriptTextExtensions.RemoveOverlap(text, result.Text) : result.Text.Trim();
        text = text.Length == 0 ? part : $"{text.TrimEnd()}{(overlaps ? " " : "\n\n")}{part}";
        // parts spoken again at the start of an overlapping segment are already in the previous segment
        var end = timed.Count == 0 ? 0 : timed[^1].End;
        timed.AddRange(result.Segments
          .Select(s => new TranscriptSegment { Start = start + s.Start, End = start + s.End, Text = s.Text })
          .Where(s => !overlaps || s.Start >= end));
        report?.Invoke(0.05 + (0.95 * (index + 1) / segments.Count));
      }

      return (text.Trim(), timed);
    }
    finally
    {
      Directory.Delete(folder, recursive: true);
    }
  }

  private async Task<string> Prepare(string text, AiPrompt prompt, AiJob job, AiConfiguration configuration, Action<double>? report, CancellationToken cancellationToken)
  {
    var system = prompt.Text + AiPrompts.Rules;
    var budget = Budget(configuration, system);
    if (text.EstimateTokens() * 2 <= budget)
    {
      var (content, truncated) = await client.Chat(configuration, system, text, cancellationToken).ConfigureAwait(false);
      if (!truncated && (prompt.Mode == AiPromptMode.Summarize || IsComplete(text, content)))
      {
        return content;
      }
    }

    job.Outline ??= await Outline(text, configuration, Part(report, 0, 0.3), cancellationToken).ConfigureAwait(false);
    aiRepository.Update(job);
    return prompt.Mode == AiPromptMode.Summarize
      ? await Summarize(text, system, job.Outline, budget, configuration, Part(report, 0.3, 1), cancellationToken).ConfigureAwait(false)
      : await Format(text, system + AiPrompts.Continue, job.Outline, budget, configuration, Part(report, 0.3, 1), cancellationToken).ConfigureAwait(false);
  }

  private async Task<string> Outline(string text, AiConfiguration configuration, Action<double>? report, CancellationToken cancellationToken)
  {
    var chunkTokens = Budget(configuration, AiPrompts.Outline) - (2 * OutlineTokens);
    EnsureChunkSize(chunkTokens);
    var outline = string.Empty;
    var chunks = text.SplitIntoChunks(chunkTokens);
    for (var index = 0; index < chunks.Count; index++)
    {
      outline = await Complete(configuration, AiPrompts.Outline, $"Outline so far:\n{outline}\n\nNext part of the transcript:\n{chunks[index]}", cancellationToken).ConfigureAwait(false);
      report?.Invoke((index + 1d) / chunks.Count);
    }

    return outline;
  }

  private async Task<string> Format(string text, string system, string outline, int budget, AiConfiguration configuration, Action<double>? report, CancellationToken cancellationToken)
  {
    var chunkTokens = (budget - outline.EstimateTokens() - (TailWords * 2)) / 2;
    EnsureChunkSize(chunkTokens);
    var result = string.Empty;
    var chunks = text.SplitIntoChunks(chunkTokens);
    for (var index = 0; index < chunks.Count; index++)
    {
      result = Join(result, await FormatPart(chunks[index], result, system, outline, configuration, cancellationToken).ConfigureAwait(false));
      report?.Invoke((index + 1d) / chunks.Count);
    }

    return result;
  }

  private async Task<string> FormatPart(string chunk, string done, string system, string outline, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    var previous = done.Length == 0 ? "This is the first part." : done.Tail(TailWords);
    var (content, truncated) = await client.Chat(configuration, system,
      $"Outline of the whole recording:\n{outline}\n\nEnd of the already formatted text:\n{previous}\n\nNext part of the transcript:\n{chunk}", cancellationToken).ConfigureAwait(false);
    if (!truncated && IsComplete(chunk, content))
    {
      return content;
    }

    // a part, which the model shortens or repeats even when it is small, is kept as transcribed, so no content is lost or doubled
    if (!truncated && chunk.EstimateTokens() / 2 < MinChunkTokens)
    {
      return chunk;
    }

    var result = string.Empty;
    foreach (var half in Halve(chunk))
    {
      result = Join(result, await FormatPart(half, Join(done, result), system, outline, configuration, cancellationToken).ConfigureAwait(false));
    }

    return result;
  }

  private async Task<string> Summarize(string text, string system, string outline, int budget, AiConfiguration configuration, Action<double>? report, CancellationToken cancellationToken)
  {
    var answerReserve = budget / 3;
    var chunkTokens = budget - outline.EstimateTokens() - answerReserve;
    EnsureChunkSize(chunkTokens);
    var notes = new List<string>();
    var chunks = text.SplitIntoChunks(chunkTokens);
    for (var index = 0; index < chunks.Count; index++)
    {
      notes.AddRange(await Notes(chunks[index], outline, configuration, cancellationToken).ConfigureAwait(false));
      report?.Invoke(0.8 * (index + 1) / chunks.Count);
    }

    while (notes.Sum(n => n.EstimateTokens()) > chunkTokens)
    {
      if (notes.Count == 1)
      {
        throw new AiRequestException("The notes of the recording do not fit into the context window of the chat model.", permanent: true);
      }

      var condensed = new List<string>();
      for (var index = 0; index < notes.Count; index += 2)
      {
        condensed.Add(index + 1 < notes.Count
          ? await Complete(configuration, AiPrompts.Condense, $"{notes[index]}\n\n{notes[index + 1]}", cancellationToken).ConfigureAwait(false)
          : notes[index]);
      }

      notes = condensed;
    }

    return await Complete(configuration, system,
      $"Outline of the whole recording:\n{outline}\n\nNotes of all parts in their order:\n{string.Join("\n\n", notes)}", cancellationToken).ConfigureAwait(false);
  }

  private async Task<IList<string>> Notes(string chunk, string outline, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    var (content, truncated) = await client.Chat(configuration, AiPrompts.Notes, $"Outline of the whole recording:\n{outline}\n\nPart of the transcript:\n{chunk}", cancellationToken).ConfigureAwait(false);
    if (!truncated)
    {
      return [content];
    }

    var notes = new List<string>();
    foreach (var half in Halve(chunk))
    {
      notes.AddRange(await Notes(half, outline, configuration, cancellationToken).ConfigureAwait(false));
    }

    return notes;
  }

  private async Task<string?> GenerateTitle(string text, AiJob job, AiConfiguration configuration, CancellationToken cancellationToken)
  {
    if (job.Outline == null && text.EstimateTokens() > Budget(configuration, AiPrompts.Title) - OutlineTokens)
    {
      job.Outline = await Outline(text, configuration, null, cancellationToken).ConfigureAwait(false);
      aiRepository.Update(job);
    }

    var source = job.Outline ?? text;
    var answer = await Complete(configuration, AiPrompts.Title, source, cancellationToken).ConfigureAwait(false);
    if (answer.WithoutThinking().Split('\n').FirstOrDefault()?.WordCount() > TranscriptTextExtensions.MaxTitleWords)
    {
      answer = await Complete(configuration, AiPrompts.Title + "\nYour last title was too long. Use at most seven words.", source, cancellationToken).ConfigureAwait(false);
    }

    return answer.ToTitle();
  }

  private async Task Embed(Guid recordId, string text, AiEndpoint endpoint, Action<double>? report, CancellationToken cancellationToken)
  {
    var chunks = text.SplitIntoChunks(EmbeddingChunkTokens);
    var embedded = new List<(string Content, float[] Vector)>();
    foreach (var batch in chunks.Chunk(EmbeddingBatch))
    {
      var vectors = await client.Embed(endpoint, batch, cancellationToken).ConfigureAwait(false);
      embedded.AddRange(batch.Zip(vectors));
      report?.Invoke((double)embedded.Count / chunks.Count);
    }

    await vectorStore.Replace(recordId, endpoint.Model, embedded).ConfigureAwait(false);
  }

  private async Task<string> Complete(AiConfiguration configuration, string system, string user, CancellationToken cancellationToken)
  {
    var (content, truncated) = await client.Chat(configuration, system, user, cancellationToken).ConfigureAwait(false);
    return truncated
      ? throw new AiRequestException("The answer of the chat model was cut off. Increase the context window of the model.", permanent: true)
      : content;
  }

  private static IList<string> Halve(string chunk)
  {
    var tokens = chunk.EstimateTokens() / 2;
    if (tokens < MinChunkTokens)
    {
      throw new AiRequestException("The answer of the chat model was cut off even for a small part. Increase the context window of the model.", permanent: true);
    }

    return chunk.SplitIntoChunks(tokens);
  }

  private static void EnsureChunkSize(int chunkTokens)
  {
    if (chunkTokens < MinChunkTokens)
    {
      throw new AiRequestException("The context window of the chat model is too small for the prompt.", permanent: true);
    }
  }

  private static bool IsComplete(string input, string output)
  {
    var words = input.WordCount();
    var answer = output.WordCount();
    return answer >= words * MinCompleteness && answer <= (words * MaxCompleteness) + Math.Min(LabelWords, Math.Max(MinLabelWords, words / 5));
  }

  private static string Join(string text, string part) => text.Length == 0 ? part.Trim() : $"{text.TrimEnd()}\n\n{part.Trim()}";
}
