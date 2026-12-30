using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System;
using System.Threading;

namespace Media.API.Services.Ai;

/// <summary>
/// An AI job processed right now with its progress over all steps. Cancelling it stops the processing.
/// </summary>
/// <remarks>
/// Starts the processing of the job.
/// </remarks>
/// <param name="job">The processed job, whose step changes while it is processed.</param>
/// <param name="stoppingToken">Cancels when the service stops.</param>
public sealed class AiRun(AiJob job, CancellationToken stoppingToken) : IProgress<double>, IDisposable
{
  // transcription, preparation, title and embedding count the same
  private const int Steps = (int)AiJobStep.Embed + 1;

  private readonly CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
  private double progress = (double)(int)job.Step / Steps;

  /// <summary>
  /// The processed job.
  /// </summary>
  public AiJob Job { get; } = job;

  /// <summary>
  /// Cancels the processing when the service stops or an admin cancels the job.
  /// </summary>
  public CancellationToken Token => cancellation.Token;

  /// <summary>
  /// The progress of the whole job from 0 to 1. Every step counts the same, skipped steps count as done, and the progress never goes back.
  /// </summary>
  public double Progress => Volatile.Read(ref progress);

  /// <summary>
  /// Reports the progress of the current step of the job from 0 to 1.
  /// </summary>
  /// <param name="value">The progress of the current step.</param>
  public void Report(double value)
  {
    var total = ((int)Job.Step + Math.Clamp(value, 0, 1)) / Steps;
    double current;
    do
    {
      current = Volatile.Read(ref progress);
      if (total <= current)
      {
        return;
      }
    }
    while (Interlocked.CompareExchange(ref progress, total, current) != current);
  }

  /// <summary>
  /// Stops the processing.
  /// </summary>
  public void Cancel() => cancellation.Cancel();

  public void Dispose() => cancellation.Dispose();
}
