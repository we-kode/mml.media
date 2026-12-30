using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Lets requests an admin waits for go first: the processing of jobs sends no new request, while such a request runs.
/// </summary>
public class AiPriority
{
  private readonly Lock gate = new();
  private int waiting;
  private TaskCompletionSource idle = Completed();

  /// <summary>
  /// Holds back the processing of jobs until the returned object is disposed.
  /// </summary>
  public IDisposable Enter()
  {
    lock (gate)
    {
      if (waiting++ == 0)
      {
        idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      }
    }

    return new Entry(this);
  }

  /// <summary>
  /// Completes when no admin waits.
  /// </summary>
  /// <param name="cancellationToken">Cancels the waiting.</param>
  public Task WhenIdle(CancellationToken cancellationToken)
  {
    lock (gate)
    {
      return idle.Task.WaitAsync(cancellationToken);
    }
  }

  private void Leave()
  {
    lock (gate)
    {
      if (--waiting == 0)
      {
        idle.SetResult();
      }
    }
  }

  private static TaskCompletionSource Completed()
  {
    var source = new TaskCompletionSource();
    source.SetResult();
    return source;
  }

  private sealed class Entry(AiPriority priority) : IDisposable
  {
    private bool disposed;

    public void Dispose()
    {
      if (!disposed)
      {
        disposed = true;
        priority.Leave();
      }
    }
  }
}
