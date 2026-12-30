using Media.Application.Extensions;
using System;
using System.Linq;
using Xunit;

namespace Media.Test.Livestreaming;

public class LevelAnalyzerTests
{
  private const int SampleRate = 16000;

  private static short[] Sine(double frequency, double amplitude, int count = 800) =>
    [.. Enumerable.Range(0, count).Select(i => (short)(amplitude * 32767 * Math.Sin(2 * Math.PI * frequency * i / SampleRate)))];

  [Fact]
  public void Analyze_Silence_IsZero()
  {
    var level = LevelAnalyzer.Analyze(new short[800], SampleRate);

    Assert.Equal(0, level.Level);
    Assert.All(level.Bands, band => Assert.Equal(0, band));
  }

  [Fact]
  public void Analyze_FullScaleSine_IsLoud()
  {
    Assert.InRange(LevelAnalyzer.Analyze(Sine(1000, 1), SampleRate).Level, 0.97f, 1f);
  }

  [Theory]
  [InlineData(0.1, 20)]
  [InlineData(0.01, 40)]
  public void Analyze_QuieterSine_FollowsDecibels(double amplitude, double attenuation)
  {
    var expected = (float)((60 - attenuation) / 60);

    Assert.InRange(LevelAnalyzer.Analyze(Sine(1000, amplitude), SampleRate).Level, expected - 0.03f, expected + 0.03f);
  }

  [Theory]
  [InlineData(100, 0)]
  [InlineData(1000, 4)]
  [InlineData(6000, 7)]
  public void Analyze_Sine_IsLoudestInItsBand(double frequency, int band)
  {
    var bands = LevelAnalyzer.Analyze(Sine(frequency, 0.5), SampleRate).Bands;

    Assert.Equal(LevelAnalyzer.BandCount, bands.Length);
    Assert.Equal(band, Array.IndexOf(bands, bands.Max()));
    Assert.InRange(bands[band], 0.8f, 1f);
  }

  [Fact]
  public void Analyze_EmptyWindow_IsZero()
  {
    Assert.Equal(0, LevelAnalyzer.Analyze([], SampleRate).Level);
  }
}
