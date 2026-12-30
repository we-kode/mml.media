using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Ai;

/// <summary>
/// The AI jobs processed right now, which admins cancel here, and the signal, which wakes the processing when jobs were added.
/// </summary>
public class AiActivity : IAiJobNotifier
{
  private readonly ConcurrentDictionary<Guid, AiRun> runs = new();
  private readonly Lock gate = new();
  private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

  /// <summary>
  /// The records processed right now.
  /// </summary>
  public IReadOnlyCollection<Guid> Running => [.. runs.Keys];

  /// <summary>
  /// Marks the job as processed.
  /// </summary>
  /// <param name="job">The processed job.</param>
  /// <param name="stoppingToken">Cancels when the service stops.</param>
  /// <returns>The run, which must be passed to <see cref="Finish"/>.</returns>
  public AiRun Start(AiJob job, CancellationToken stoppingToken)
  {
    var run = new AiRun(job, stoppingToken);
    runs[job.RecordId] = run;
    return run;
  }

  /// <summary>
  /// Marks the job of the run as no longer processed.
  /// </summary>
  /// <param name="run">The run returned by <see cref="Start"/>.</param>
  public void Finish(AiRun run)
  {
    runs.TryRemove(new KeyValuePair<Guid, AiRun>(run.Job.RecordId, run));
    run.Dispose();
  }

  /// <summary>
  /// Returns the run of the record or null if it is not processed right now.
  /// </summary>
  /// <param name="recordId">The record.</param>
  public AiRun? Find(Guid recordId) => runs.TryGetValue(recordId, out var run) ? run : null;

  /// <summary>
  /// Cancels the processing of the record, if it is processed right now.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <returns>Whether the record was processed.</returns>
  public bool Cancel(Guid recordId)
  {
    if (!runs.TryGetValue(recordId, out var run))
    {
      return false;
    }

    try
    {
      run.Cancel();
    }
    catch (ObjectDisposedException)
    {
      // the processing finished meanwhile
    }

    return true;
  }

  public void JobsChanged()
  {
    lock (gate)
    {
      changed.TrySetResult();
      changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }
  }

  /// <summary>
  /// Completes with the next call of <see cref="JobsChanged"/>. Get it before looking for due jobs, so a change while they are
  /// processed is not missed.
  /// </summary>
  public Task NextChange
  {
    get
    {
      lock (gate)
      {
        return changed.Task;
      }
    }
  }
}
