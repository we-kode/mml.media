using Media.API.Extensions;
using Media.API.Middleware;
using Media.API.Services.Ai;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Exceptions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Processes the AI jobs while the AI processing is enabled. Jobs are processed one after another; with parallel processing one record
/// is transcribed while another one is prepared. With staged processing the due jobs are processed step by step: first all
/// transcriptions, then all preparations, titles and embeddings, so a local server switches its models less often. The worker wakes when jobs are added and checks every minute for jobs due again.
/// Failed jobs are retried with growing delays until they fail finally. On start and every hour it schedules embeddings of
/// transcribed records, which lack embeddings of the configured model.
/// </summary>
internal class AiWorker(
  IAiSettingsService settingsService,
  IAiRepository aiRepository,
  IAiProcessor processor,
  IVectorStore vectorStore,
  IAiJobScheduler scheduler,
  AiActivity activity,
  ILogger<AiWorker> logger) : BackgroundService
{
  /// <summary>Attempts after which a job fails finally.</summary>
  public const int MaxAttempts = 5;

  private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
  private static readonly TimeSpan EmbeddingCheckInterval = TimeSpan.FromHours(1);
  private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMinutes(1);
  private const int MaxErrorLength = 500;

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    await InfrastructureStartup.Retry("Vector store", vectorStore.Ensure, TimeSpan.FromMinutes(5)).ConfigureAwait(false);
    await Task.WhenAll(Run(preparation: false, stoppingToken), Run(preparation: true, stoppingToken)).ConfigureAwait(false);
  }

  // the main loop processes all steps of a job, or only the transcription with parallel processing; the preparation loop
  // processes the other steps of transcribed jobs and is only active with parallel processing
  private async Task Run(bool preparation, CancellationToken stoppingToken)
  {
    var nextEmbeddingCheck = DateTime.MinValue;
    while (!stoppingToken.IsCancellationRequested)
    {
      var change = activity.NextChange;
      try
      {
        if (!preparation && DateTime.UtcNow >= nextEmbeddingCheck)
        {
          nextEmbeddingCheck = DateTime.UtcNow + EmbeddingCheckInterval;
          await scheduler.ScheduleMissingEmbeddings().ConfigureAwait(false);
        }

        while (!stoppingToken.IsCancellationRequested && settingsService.Current() is { Enabled: true } configuration
          && (!preparation || configuration.ParallelProcessing)
          && Next(configuration, preparation) is { } job)
        {
          var singleStep = configuration.StagedProcessing || (!preparation && configuration.ParallelProcessing);
          await Process(job, configuration, singleStep, stoppingToken).ConfigureAwait(false);
          if (singleStep)
          {
            activity.JobsChanged();
          }
        }
      }
      catch (Exception e) when (TransientFailureHandler.IsTransient(e))
      {
        logger.LogWarning("AI worker paused, because a service is temporarily unavailable: {Error}", e.GetBaseException().Message);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        logger.LogError(e, "AI worker failed.");
      }

      try
      {
        await change.WaitAsync(Interval, stoppingToken).ConfigureAwait(false);
      }
      catch (TimeoutException)
      {
        // jobs due again after a failure are found without a change
      }
    }
  }

  private AiJob? Next(AiConfiguration configuration, bool preparation)
  {
    var (from, to) = !configuration.ParallelProcessing ? (AiJobStep.Transcribe, AiJobStep.Embed)
      : preparation ? (AiJobStep.Prepare, AiJobStep.Embed)
      : (AiJobStep.Transcribe, AiJobStep.Transcribe);
    return aiRepository.NextDue(DateTime.UtcNow, from, to, activity.Running, configuration.StagedProcessing);
  }

  private async Task Process(AiJob job, AiConfiguration configuration, bool singleStep, CancellationToken stoppingToken)
  {
    var run = activity.Start(job, stoppingToken);
    var cancellationToken = run.Token;
    try
    {
      await processor.Process(job, configuration, singleStep, run, cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
    {
      if (logger.IsEnabled(LogLevel.Information))
      {
        logger.LogInformation("AI processing of record '{RecordId}' was cancelled.", job.RecordId);
      }
    }
    catch (Exception e) when (!stoppingToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested && !TransientFailureHandler.IsTransient(e))
    {
      job.Attempts++;
      job.LastError = e.Message.Length > MaxErrorLength ? e.Message[..MaxErrorLength] : e.Message;
      job.Failed = (e is AiRequestException { Permanent: true }) || job.Attempts >= MaxAttempts;
      job.NextAttemptAt = DateTime.UtcNow + (FirstRetryDelay * Math.Pow(4, job.Attempts - 1));
      aiRepository.Update(job);
      logger.LogWarning("AI processing of record '{RecordId}' failed (attempt {Attempt}): {Error}", job.RecordId, job.Attempts, job.LastError);
    }
    finally
    {
      activity.Finish(run);
    }
  }
}
