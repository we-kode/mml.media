using Media.API.HostedServices;
using Microsoft.Extensions.Logging;
using Moq;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test;

public class PeriodicWorkerTests
{
  private readonly Mock<ILogger> logger = new();

  private sealed class Worker(ILogger logger, Func<int, CancellationToken, Task> work, bool runsOnStartup = true) : PeriodicWorker(TimeSpan.FromMilliseconds(20), logger)
  {
    private int runs;

    public int Runs => runs;

    protected override bool RunsOnStartup => runsOnStartup;

    protected override Task Work(DateTime nowUtc, CancellationToken stoppingToken) => work(Interlocked.Increment(ref runs), stoppingToken);
  }

  private void VerifyLogged(LogLevel level) => logger.Verify(l => l.Log(level, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);

  [Fact]
  public async Task Failure_IsLoggedAndTheWorkIsRepeated()
  {
    var repeated = new TaskCompletionSource();
    using var worker = new Worker(logger.Object, (run, _) =>
    {
      if (run == 1)
      {
        throw new InvalidOperationException("failed");
      }

      repeated.TrySetResult();
      return Task.CompletedTask;
    });

    await worker.StartAsync(TestContext.Current.CancellationToken);
    await repeated.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    await worker.StopAsync(TestContext.Current.CancellationToken);

    VerifyLogged(LogLevel.Error);
  }

  [Fact]
  public async Task Timeout_DoesNotEndTheWorker()
  {
    using var worker = new Worker(logger.Object, (_, _) => throw new TaskCanceledException("timeout"));

    await worker.Run(DateTime.UtcNow, TestContext.Current.CancellationToken);

    Assert.Equal(1, worker.Runs);
  }

  [Fact]
  public async Task Stop_CancelsTheWorkWithoutFailure()
  {
    var started = new TaskCompletionSource();
    using var worker = new Worker(logger.Object, async (_, token) =>
    {
      started.SetResult();
      await Task.Delay(Timeout.Infinite, token);
    });

    await worker.StartAsync(TestContext.Current.CancellationToken);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    await worker.StopAsync(TestContext.Current.CancellationToken);

    logger.VerifyNoOtherCalls();
  }
}
