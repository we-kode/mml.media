using Media.Application.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Runs one ffmpeg process. It is killed with all its children, when it is cancelled or produces no output for longer than the watchdog time.
/// Only the last lines of the error output are kept, redacted from credentials.
/// </summary>
public static partial class FfmpegProcess
{
  /// <summary>
  /// Number of kept lines of the error output.
  /// </summary>
  public const int KeptLines = 50;

  // a child process, which keeps the pipes open, does not block the end
  private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(10);

  /// <summary>
  /// Arguments, which make ffmpeg report its progress every second on the error output. The watchdog relies on them.
  /// </summary>
  public static readonly string[] ProgressArguments = ["-hide_banner", "-nostdin", "-loglevel", "warning", "-stats_period", "1", "-progress", "pipe:2"];

  /// <summary>
  /// Runs ffmpeg until it exits, stalls or is cancelled.
  /// </summary>
  /// <param name="arguments">Arguments of ffmpeg. They must not contain credentials of sources.</param>
  /// <param name="input">Writes the input of ffmpeg, or null if ffmpeg reads no standard input.</param>
  /// <param name="output">Reads the output of ffmpeg, or null if ffmpeg writes no standard output.</param>
  /// <param name="redact">Removes credentials from a line of the error output.</param>
  /// <param name="watchdog">Time without any output, after which the process is killed.</param>
  /// <param name="cancellationToken">Kills the process.</param>
  /// <param name="executable">Path of ffmpeg.</param>
  /// <returns>The result of the process.</returns>
  public static async Task<FfmpegExit> Run(
    IReadOnlyList<string> arguments,
    Func<Stream, CancellationToken, Task>? input,
    Func<Stream, CancellationToken, Task>? output,
    Func<string, string> redact,
    TimeSpan watchdog,
    CancellationToken cancellationToken,
    string executable = "ffmpeg")
  {
    var start = new ProcessStartInfo(executable)
    {
      RedirectStandardInput = input != null,
      RedirectStandardOutput = output != null,
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true,
    };
    foreach (var argument in arguments)
    {
      start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("ffmpeg could not be started.");
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    var lines = new Queue<string>();
    var lastActivity = new Activity();
    var stalled = false;

    var errorTask = Task.Run(async () =>
    {
      while (await process.StandardError.ReadLineAsync(stop.Token).ConfigureAwait(false) is { } line)
      {
        lastActivity.Touch();
        if (IsProgressLine(line))
        {
          continue;
        }

        lock (lines)
        {
          lines.Enqueue(redact(line));
          while (lines.Count > KeptLines)
          {
            lines.Dequeue();
          }
        }
      }
    }, CancellationToken.None);
    var inputTask = input == null ? Task.CompletedTask : Task.Run(async () =>
    {
      try
      {
        await input(process.StandardInput.BaseStream, stop.Token).ConfigureAwait(false);
      }
      catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
      {
        // a failing source ends the input, ffmpeg then exits and the reason is kept with its output
        lock (lines)
        {
          lines.Enqueue(redact($"Input failed: {e.Message}"));
        }
      }
      finally
      {
        try
        {
          process.StandardInput.Close();
        }
        catch (IOException)
        {
        }
      }
    }, CancellationToken.None);
    var outputTask = output == null ? Task.CompletedTask : Task.Run(() => output(new ActivityStream(process.StandardOutput.BaseStream, lastActivity), stop.Token), CancellationToken.None);

    try
    {
      while (!process.HasExited)
      {
        if (lastActivity.Elapsed > watchdog)
        {
          stalled = true;
          break;
        }

        try
        {
          await process.WaitForExitAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(1), stop.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
      }
    }
    catch (OperationCanceledException)
    {
    }
    finally
    {
      if (!process.HasExited)
      {
        process.Kill(entireProcessTree: true);
      }
      else if (!cancellationToken.IsCancellationRequested)
      {
        // the pipes can still contain the end of the output after the exit
        await Task.WhenAny(Task.WhenAll(Ignore(outputTask), Ignore(errorTask)), Task.Delay(DrainTimeout, cancellationToken)).ConfigureAwait(false);
      }

      await stop.CancelAsync().ConfigureAwait(false);
      await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
      await Task.WhenAll(Ignore(errorTask), Ignore(inputTask), Ignore(outputTask)).ConfigureAwait(false);
    }

    lock (lines)
    {
      return new FfmpegExit(stalled || cancellationToken.IsCancellationRequested ? null : process.ExitCode, stalled, [.. lines]);
    }
  }

  private static async Task Ignore(Task task)
  {
    try
    {
      await task.ConfigureAwait(false);
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
    {
    }
  }

  /// <summary>
  /// Returns whether a line of the error output is a progress report of ffmpeg like <c>out_time_ms=1000</c> or <c>speed= 1.1x</c>.
  /// </summary>
  /// <param name="line">The line of the error output.</param>
  /// <returns>True for progress reports, which are not kept as error lines.</returns>
  public static bool IsProgressLine(string line) => ProgressLine().IsMatch(line);

  [GeneratedRegex(@"^[a-z0-9_]+=\s*\S*$")]
  private static partial Regex ProgressLine();

  private sealed class Activity
  {
    private long lastTicks = Environment.TickCount64;

    public TimeSpan Elapsed => TimeSpan.FromMilliseconds(Environment.TickCount64 - Volatile.Read(ref lastTicks));

    public void Touch() => Volatile.Write(ref lastTicks, Environment.TickCount64);
  }

  private sealed class ActivityStream(Stream inner, Activity activity) : Stream
  {
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
      Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private int Count(int read)
    {
      if (read > 0)
      {
        activity.Touch();
      }

      return read;
    }
  }
}
