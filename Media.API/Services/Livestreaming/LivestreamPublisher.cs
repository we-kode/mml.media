using Media.Application.Models;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.IO;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Keeps the ffmpeg process of one livestream running. After every exit the process is started again, waiting 1 second at first and up to
/// 30 seconds, if it exits again quickly. A process, which ran for a minute, starts again after 1 second.
/// </summary>
public class LivestreamPublisher(
  Guid id,
  Func<CancellationToken, Task<PublisherPlan?>> createPlan,
  ILogger logger,
  Func<IReadOnlyList<string>, Func<Stream, CancellationToken, Task>?, Func<string, string>, CancellationToken, Task<FfmpegExit>>? run = null,
  (TimeSpan Min, TimeSpan Max)? backoff = null)
{
  /// <summary>
  /// Time without output of ffmpeg, after which it is started again.
  /// </summary>
  public static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(5);

  /// <summary>
  /// Shortest and longest wait before a new start.
  /// </summary>
  public static readonly (TimeSpan Min, TimeSpan Max) Backoff = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));

  /// <summary>
  /// Running time after which the wait before a new start is reset.
  /// </summary>
  public static readonly TimeSpan StableTime = TimeSpan.FromMinutes(1);

  private readonly ConcurrentQueue<DateTimeOffset> restarts = new();
  private string? lastError;
  private long startedTicks;
  private readonly (TimeSpan Min, TimeSpan Max) waits = backoff ?? Backoff;
  private readonly Func<IReadOnlyList<string>, Func<Stream, CancellationToken, Task>?, Func<string, string>, CancellationToken, Task<FfmpegExit>> runProcess =
    run ?? ((arguments, input, redact, token) => FfmpegProcess.Run(arguments, input, null, redact, Watchdog, token));

  /// <summary>
  /// Id of the livestream.
  /// </summary>
  public Guid Id => id;

  /// <summary>
  /// Whether ffmpeg runs at the moment.
  /// </summary>
  public bool Running { get; private set; }

  /// <summary>
  /// Whether the source can not be used, e.g. because its address is not allowed or its credentials can not be decrypted.
  /// </summary>
  public bool Failed { get; private set; }

  /// <summary>
  /// Last lines of the error output of the last exit without credentials, or null, once ffmpeg runs again stable.
  /// </summary>
  public string? LastError => Running && DateTimeOffset.UtcNow.UtcTicks - Interlocked.Read(ref startedTicks) >= StableTime.Ticks ? null : lastError;

  /// <summary>
  /// Number of new starts within the last 24 hours.
  /// </summary>
  public int RestartsToday
  {
    get
    {
      while (restarts.TryPeek(out var oldest) && oldest < DateTimeOffset.UtcNow.AddDays(-1))
      {
        restarts.TryDequeue(out _);
      }

      return restarts.Count;
    }
  }

  /// <summary>
  /// Runs ffmpeg again and again until cancelled.
  /// </summary>
  /// <param name="cancellationToken">Stops the publisher.</param>
  public async Task Run(CancellationToken cancellationToken)
  {
    var wait = waits.Min;
    while (!cancellationToken.IsCancellationRequested)
    {
      try
      {
        var plan = await createPlan(cancellationToken).ConfigureAwait(false);
        Failed = plan == null;
        if (plan == null)
        {
          await Task.Delay(waits.Max, cancellationToken).ConfigureAwait(false);
          continue;
        }

        var started = DateTimeOffset.UtcNow;
        Interlocked.Exchange(ref startedTicks, started.UtcTicks);
        Running = true;
        FfmpegExit exit;
        try
        {
          exit = await runProcess(plan.Arguments, plan.Input, plan.Redact, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
          Running = false;
          plan.Release?.Invoke();
        }

        if (cancellationToken.IsCancellationRequested)
        {
          return;
        }

        lastError = string.Join('\n', exit.LastLines.TakeLast(5));
        restarts.Enqueue(DateTimeOffset.UtcNow);
        if (logger.IsEnabled(LogLevel.Warning))
        {
          logger.LogWarning("The publisher of livestream {Id} stopped (no data: {Stalled}, exit code: {ExitCode}): {Error}",
            id, exit.Stalled, exit.ExitCode, exit.LastLines.Count > 0 ? exit.LastLines[^1] : string.Empty);
        }
        wait = DateTimeOffset.UtcNow - started >= StableTime ? waits.Min : wait;
        await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
        wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, waits.Max.Ticks));
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        return;
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        logger.LogWarning("The publisher of livestream {Id} failed: {Error}.", id, e.GetType().Name);
        await Task.Delay(wait, cancellationToken).ContinueWith(_ => { }, CancellationToken.None).ConfigureAwait(false);
        wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, waits.Max.Ticks));
      }
    }
  }
}
