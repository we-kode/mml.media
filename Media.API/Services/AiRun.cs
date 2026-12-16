using Media.Application.Models.Ai;
using System;
using System.Threading;

namespace Media.API.Services;

/// <summary>
/// An AI job processed right now with the progress of its current step. Cancelling it stops the processing.
/// </summary>
public sealed class AiRun : IProgress<double>, IDisposable
{
  private readonly CancellationTokenSource cancellation;
  private double progress;

  /// <summary>
  /// Starts the processing of the job.
  /// </summary>
  /// <param name="job">The processed job, whose step changes while it is processed.</param>
  /// <param name="stoppingToken">Cancels when the service stops.</param>
  public AiRun(AiJob job, CancellationToken stoppingToken)
  {
    Job = job;
    cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
  }

  /// <summary>
  /// The processed job.
  /// </summary>
  public AiJob Job { get; }

  /// <summary>
  /// Cancels the processing when the service stops or an admin cancels the job.
  /// </summary>
  public CancellationToken Token => cancellation.Token;

  /// <summary>
  /// The progress of the current step from 0 to 1.
  /// </summary>
  public double Progress => Volatile.Read(ref progress);

  /// <summary>
  /// Reports the progress of the current step from 0 to 1.
  /// </summary>
  /// <param name="value">The progress.</param>
  public void Report(double value) => Volatile.Write(ref progress, Math.Clamp(value, 0, 1));

  /// <summary>
  /// Stops the processing.
  /// </summary>
  public void Cancel() => cancellation.Cancel();

  public void Dispose() => cancellation.Dispose();
}
