using Media.Application.Contracts.IO;
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Measures the loudness of audio files with ffmpeg, which decodes them to mono samples at a low rate.
/// </summary>
public class AudioPeaks : IAudioPeaks
{
  // samples per second, enough for the loudness of a waveform
  private const int SampleRate = 2000;

  // time without output, after which a hanging ffmpeg is stopped
  private static readonly TimeSpan Watchdog = TimeSpan.FromMinutes(1);

  // measurements at the same time, so many first requests do not start many ffmpeg processes
  private const int Parallel = 2;

  private static readonly SemaphoreSlim slots = new(Parallel);

  public async Task<byte[]> Compute(string path, TimeSpan duration, int count, CancellationToken cancellationToken)
  {
    await slots.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      return await Measure(path, duration, count, cancellationToken).ConfigureAwait(false);
    }
    finally
    {
      slots.Release();
    }
  }

  private static async Task<byte[]> Measure(string path, TimeSpan duration, int count, CancellationToken cancellationToken)
  {
    var peaks = new int[count];
    var perPart = Math.Max(1, duration.TotalSeconds * SampleRate / count);
    long index = 0;
    var exit = await FfmpegProcess.Run(
      ["-hide_banner", "-nostdin", "-loglevel", "error", "-i", path, "-vn", "-ac", "1", "-ar", SampleRate.ToString(CultureInfo.InvariantCulture), "-f", "s16le", "-"],
      input: null,
      output: async (stream, token) =>
      {
        var buffer = new byte[64 * 1024];
        var carry = -1;
        int read;
        while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
          var offset = 0;
          if (carry >= 0)
          {
            Add(peaks, perPart, index++, (short)(carry | (buffer[0] << 8)));
            offset = 1;
            carry = -1;
          }

          for (; offset + 1 < read; offset += 2)
          {
            Add(peaks, perPart, index++, BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(offset, 2)));
          }

          if (offset < read)
          {
            carry = buffer[offset];
          }
        }
      },
      redact: line => line,
      watchdog: Watchdog,
      cancellationToken).ConfigureAwait(false);
    if (exit.ExitCode != 0)
    {
      throw new IOException($"The peaks could not be measured: {string.Join(" ", exit.LastLines)}");
    }

    return Scale(peaks);
  }

  /// <summary>
  /// Scales the <paramref name="peaks"/> to the loudest one (255).
  /// </summary>
  /// <param name="peaks">Highest absolute sample of each part.</param>
  /// <returns>The scaled peaks, all 0 if the audio is silent.</returns>
  internal static byte[] Scale(int[] peaks)
  {
    var max = 0;
    foreach (var peak in peaks)
    {
      max = Math.Max(max, peak);
    }

    var scaled = new byte[peaks.Length];
    for (var i = 0; max > 0 && i < peaks.Length; i++)
    {
      scaled[i] = (byte)Math.Round(peaks[i] * 255.0 / max);
    }

    return scaled;
  }

  // the last parts take the samples of an audio longer than its duration
  private static void Add(int[] peaks, double perPart, long index, short sample)
  {
    var part = (int)Math.Min(peaks.Length - 1, index / perPart);
    peaks[part] = Math.Max(peaks[part], Math.Abs((int)sample));
  }
}
