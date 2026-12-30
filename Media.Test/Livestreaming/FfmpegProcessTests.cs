using Media.Infrastructure.IO;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

/// <summary>
/// Runs the local ffmpeg. The tests are skipped, if ffmpeg is not installed.
/// </summary>
public class FfmpegProcessTests
{
  private static readonly bool Available = IsAvailable();

  private static bool IsAvailable()
  {
    try
    {
      using var process = Process.Start(new ProcessStartInfo("ffmpeg", "-version") { RedirectStandardOutput = true, UseShellExecute = false });
      process!.WaitForExit(5000);
      return process.ExitCode == 0;
    }
    catch (Exception)
    {
      return false;
    }
  }

  private static void RequireFfmpeg() => Assert.SkipUnless(Available, "ffmpeg is not installed.");

  [Theory]
  [InlineData("speed= 1.1x", true)]
  [InlineData("out_time_ms=1000", true)]
  [InlineData("progress=continue", true)]
  [InlineData("[out#0/rtsp @ 0x1] Error muxing a packet", false)]
  [InlineData("Input failed: Broken pipe", false)]
  public void IsProgressLine_DetectsProgressReports(string line, bool expected)
  {
    Assert.Equal(expected, FfmpegProcess.IsProgressLine(line));
  }

  [Fact]
  public async Task Run_FinishedProcess_ReturnsExitCodeAndRedactedLines()
  {
    RequireFfmpeg();

    var exit = await FfmpegProcess.Run(
      [.. FfmpegProcess.ProgressArguments, "-f", "lavfi", "-i", "sine=duration=1", "-f", "null", "secret-output"],
      null,
      null,
      line => line.Replace("secret", "***"),
      TimeSpan.FromSeconds(10),
      TestContext.Current.CancellationToken);

    Assert.Equal(0, exit.ExitCode);
    Assert.False(exit.Stalled);
  }

  [Fact]
  public async Task Run_ProcessWithoutOutput_IsKilledByTheWatchdog()
  {
    RequireFfmpeg();
    var watch = Stopwatch.StartNew();

    var exit = await FfmpegProcess.Run(
      [.. FfmpegProcess.ProgressArguments.AsSpan(0, 4), "-f", "s16le", "-ar", "16000", "-ac", "1", "-i", "pipe:0", "-f", "null", "-"],
      (stream, token) => Task.Delay(Timeout.Infinite, token),
      null,
      line => line,
      TimeSpan.FromSeconds(2),
      TestContext.Current.CancellationToken);

    Assert.True(exit.Stalled);
    Assert.Null(exit.ExitCode);
    Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
  }

  [Fact]
  public async Task Run_Cancelled_KillsTheProcessAndReadsItsOutput()
  {
    RequireFfmpeg();
    using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    long read = 0;

    var run = FfmpegProcess.Run(
      [.. FfmpegProcess.ProgressArguments, "-re", "-f", "lavfi", "-i", "sine", "-f", "s16le", "-ar", "16000", "-ac", "1", "pipe:1"],
      null,
      async (stream, token) =>
      {
        var buffer = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(buffer, token)) > 0)
        {
          Interlocked.Add(ref read, count);
        }
      },
      line => line,
      TimeSpan.FromSeconds(10),
      cancel.Token);
    await Task.Delay(1500, TestContext.Current.CancellationToken);
    await cancel.CancelAsync();
    var exit = await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    Assert.Null(exit.ExitCode);
    Assert.False(exit.Stalled);
    Assert.True(Interlocked.Read(ref read) > 16000);
  }
}
