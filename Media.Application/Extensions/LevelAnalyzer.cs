using Media.Application.Models.Livestreaming;
using System;
using System.Numerics;

namespace Media.Application.Extensions;

/// <summary>
/// Computes the loudness and the loudness of 8 frequency bands of 16 bit mono audio for the visualization of livestreams.
/// </summary>
public static class LevelAnalyzer
{
  /// <summary>
  /// Number of frequency bands.
  /// </summary>
  public const int BandCount = 8;

  private static readonly (double Low, double High) Range = (90, 8000);

  private const double Floor = -60;

  /// <summary>
  /// Analyses one window of samples. The window is weighted with a Hann window and zero padded to a power of two.
  /// </summary>
  /// <param name="samples">Signed 16 bit samples.</param>
  /// <param name="sampleRate">Sample rate in Hz.</param>
  /// <returns>The loudness of the window.</returns>
  public static LivestreamLevel Analyze(ReadOnlySpan<short> samples, int sampleRate)
  {
    if (samples.Length == 0)
    {
      return new LivestreamLevel(0, new float[BandCount]);
    }

    var size = (int)BitOperations.RoundUpToPowerOf2((uint)samples.Length);
    var real = new double[size];
    var imaginary = new double[size];
    double sum = 0;
    for (var i = 0; i < samples.Length; i++)
    {
      var value = samples[i] / 32768.0;
      sum += value * value;
      real[i] = value * (0.5 - (0.5 * Math.Cos(2 * Math.PI * i / (samples.Length - 1 == 0 ? 1 : samples.Length - 1))));
    }

    Fft(real, imaginary);
    var bands = new float[BandCount];
    for (var band = 0; band < BandCount; band++)
    {
      var low = Range.Low * Math.Pow(Range.High / Range.Low, band / (double)BandCount);
      var high = Range.Low * Math.Pow(Range.High / Range.Low, (band + 1) / (double)BandCount);
      var first = Math.Max(1, (int)Math.Floor(low * size / sampleRate));
      var last = Math.Min((size / 2) - 1, Math.Max(first, (int)Math.Ceiling(high * size / sampleRate) - 1));
      double peak = 0;
      for (var bin = first; bin <= last; bin++)
      {
        peak = Math.Max(peak, Math.Sqrt((real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin])));
      }

      // a full scale sine has the amplitude size / 4 in the hann weighted spectrum
      bands[band] = Normalize(peak / (size / 4.0) / Math.Sqrt(2));
    }

    return new LivestreamLevel(Normalize(Math.Sqrt(sum / samples.Length)), bands);
  }

  private static float Normalize(double rms)
  {
    var decibel = rms <= 0 ? Floor : 20 * Math.Log10(rms * Math.Sqrt(2));
    return (float)Math.Clamp((decibel - Floor) / -Floor, 0, 1);
  }

  private static void Fft(double[] real, double[] imaginary)
  {
    var n = real.Length;
    for (int i = 1, j = 0; i < n; i++)
    {
      var bit = n >> 1;
      for (; (j & bit) != 0; bit >>= 1)
      {
        j ^= bit;
      }

      j ^= bit;
      if (i < j)
      {
        (real[i], real[j]) = (real[j], real[i]);
        (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
      }
    }

    for (var length = 2; length <= n; length <<= 1)
    {
      var angle = -2 * Math.PI / length;
      for (var start = 0; start < n; start += length)
      {
        for (var k = 0; k < length / 2; k++)
        {
          var cos = Math.Cos(angle * k);
          var sin = Math.Sin(angle * k);
          var evenIndex = start + k;
          var oddIndex = evenIndex + (length / 2);
          var oddReal = (real[oddIndex] * cos) - (imaginary[oddIndex] * sin);
          var oddImaginary = (real[oddIndex] * sin) + (imaginary[oddIndex] * cos);
          real[oddIndex] = real[evenIndex] - oddReal;
          imaginary[oddIndex] = imaginary[evenIndex] - oddImaginary;
          real[evenIndex] += oddReal;
          imaginary[evenIndex] += oddImaginary;
        }
      }
    }
  }
}
