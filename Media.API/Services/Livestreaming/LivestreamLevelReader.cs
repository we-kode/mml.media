using Media.Application.Constants.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.IO;
using Microsoft.Extensions.Logging;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Reads the loudness of livestreams, while somebody shows it. The audio is read from MediaMTX as 16 kHz mono and analysed 20 times per second.
/// A livestream is read from its first subscriber until 5 seconds after its last one.
/// </summary>
public class LivestreamLevelReader(
  MediaMtxCredentials credentials,
  MediaMtxOptions options,
  ILogger<LivestreamLevelReader> logger,
  Func<IReadOnlyList<string>, Func<Stream, CancellationToken, Task>, Func<string, string>, CancellationToken, Task<FfmpegExit>>? run = null)
{
  /// <summary>
  /// Sample rate of the analysed audio.
  /// </summary>
  public const int SampleRate = 16000;

  /// <summary>
  /// Samples between two analyses: 50 ms, so 20 values per second.
  /// </summary>
  public const int Hop = SampleRate / 20;

  /// <summary>
  /// Samples of one analysed window.
  /// </summary>
  public const int Window = 1024;

  /// <summary>
  /// Time a livestream is still read after its last subscriber left.
  /// </summary>
  public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

  private readonly Dictionary<Guid, Reader> readers = [];
  private readonly Func<IReadOnlyList<string>, Func<Stream, CancellationToken, Task>, Func<string, string>, CancellationToken, Task<FfmpegExit>> runProcess =
    run ?? ((arguments, output, redact, token) => FfmpegProcess.Run(arguments, null, output, redact, LivestreamPublisher.Watchdog, token));

  private sealed class Reader
  {
    public int Subscribers { get; set; }

    public CancellationTokenSource Stop { get; } = new();

    public CancellationTokenSource? Linger { get; set; }
  }

  /// <summary>
  /// Raised for every analysed window of a livestream.
  /// </summary>
  public event Action<Guid, LivestreamLevel>? Updated;

  /// <summary>
  /// Starts reading a livestream, if it is not read yet.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>Stops the subscription, when disposed.</returns>
  public IDisposable Subscribe(Guid id)
  {
    lock (readers)
    {
      if (!readers.TryGetValue(id, out var reader))
      {
        reader = new Reader();
        readers[id] = reader;
        _ = Task.Run(() => Read(id, reader.Stop.Token), CancellationToken.None);
      }

      reader.Linger?.Cancel();
      reader.Linger = null;
      reader.Subscribers++;
    }

    return new Subscription(() => Unsubscribe(id));
  }

  /// <summary>
  /// Returns whether a livestream is read at the moment.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>True, while the livestream has subscribers or is in its grace time.</returns>
  public bool IsReading(Guid id)
  {
    lock (readers)
    {
      return readers.ContainsKey(id);
    }
  }

  private void Unsubscribe(Guid id)
  {
    lock (readers)
    {
      if (!readers.TryGetValue(id, out var reader) || --reader.Subscribers > 0)
      {
        return;
      }

      var linger = new CancellationTokenSource();
      reader.Linger = linger;
      _ = Task.Delay(Grace, linger.Token).ContinueWith(task =>
      {
        lock (readers)
        {
          if (task.IsCanceled || reader.Subscribers > 0)
          {
            return;
          }

          readers.Remove(id);
          reader.Stop.Cancel();
        }
      }, TaskScheduler.Default);
    }
  }

  private async Task Read(Guid id, CancellationToken cancellationToken)
  {
    var path = LivestreamPaths.Live(id);
    var password = credentials.PathPassword(path);
    var wait = TimeSpan.FromSeconds(1);
    while (!cancellationToken.IsCancellationRequested)
    {
      try
      {
        await runProcess(
          [.. FfmpegProcess.ProgressArguments, "-rtsp_transport", "tcp", "-fflags", "nobuffer", "-i", credentials.InternalUrl(options.RtspUrl, path),
            "-vn", "-ac", "1", "-ar", SampleRate.ToString(), "-f", "s16le", "pipe:1"],
          (stream, token) => Analyze(id, stream, token),
          line => line.Replace(password, "***", StringComparison.Ordinal),
          cancellationToken).ConfigureAwait(false);
        await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
        wait = TimeSpan.FromSeconds(Math.Min(wait.TotalSeconds * 2, 10));
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        return;
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        logger.LogWarning("The loudness of livestream {Id} can not be read: {Error}.", id, e.GetType().Name);
        await Task.Delay(wait, cancellationToken).ContinueWith(_ => { }, CancellationToken.None).ConfigureAwait(false);
      }
    }
  }

  /// <summary>
  /// Analyses 16 bit mono samples from a stream every <see cref="Hop"/> samples over the last <see cref="Window"/> samples.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="stream">The samples.</param>
  /// <param name="cancellationToken">Stops the analysis.</param>
  internal async Task Analyze(Guid id, Stream stream, CancellationToken cancellationToken)
  {
    var window = new short[Window];
    var bytes = new byte[Hop * 2];
    while (!cancellationToken.IsCancellationRequested)
    {
      await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
      Array.Copy(window, Hop, window, 0, Window - Hop);
      for (var i = 0; i < Hop; i++)
      {
        window[Window - Hop + i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
      }

      Updated?.Invoke(id, LevelAnalyzer.Analyze(window, SampleRate));
    }
  }

  private sealed class Subscription(Action dispose) : IDisposable
  {
    private int disposed;

    public void Dispose()
    {
      if (Interlocked.Exchange(ref disposed, 1) == 0)
      {
        dispose();
      }
    }
  }
}
