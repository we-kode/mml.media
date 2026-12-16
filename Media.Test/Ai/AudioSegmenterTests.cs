using Media.Infrastructure.IO;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AudioSegmenterTests
{
  [Fact]
  public void PlanCuts_KeepsShortAudioInOneSegment()
  {
    var segment = Assert.Single(AudioSegmenter.PlanCuts(650, []));

    Assert.Equal((0d, 650d, false), segment);
  }

  [Fact]
  public void PlanCuts_CutsAtTheLatestSilenceBeforeTheTarget()
  {
    var segments = AudioSegmenter.PlanCuts(1250, [100, 540, 580, 700]);

    Assert.Equal(2, segments.Count);
    Assert.Equal((0d, 580d, false), segments[0]);
    Assert.Equal((580d, 1250d, false), segments[1]);
  }

  [Fact]
  public void PlanCuts_OverlapsWithoutSilence()
  {
    var segments = AudioSegmenter.PlanCuts(3600, []);

    Assert.Equal(6, segments.Count);
    Assert.Equal((0d, 600d, false), segments[0]);
    Assert.Equal(600 - AudioSegmenter.Overlap, segments[1].Start);
    Assert.True(segments[1].Overlaps);
    Assert.Equal(3600d, segments[^1].End);
    Assert.All(segments, s => Assert.True(s.End - s.Start <= AudioSegmenter.SegmentSeconds + AudioSegmenter.SilenceWindow));
  }

  /// <summary>
  /// Runs ffmpeg on the recording, whose path is set in the environment variable MEDIA_TEST_AUDIO.
  /// </summary>
  [Fact]
  public async Task Split_CutsARealRecordingIntoSmallSegments()
  {
    var input = Environment.GetEnvironmentVariable("MEDIA_TEST_AUDIO");
    Assert.SkipWhen(string.IsNullOrEmpty(input), "MEDIA_TEST_AUDIO is not set.");
    var folder = TestEnvironment.CreateTempFolder();
    try
    {
      var segments = await new AudioSegmenter().Split(input!, folder, CancellationToken.None);

      Assert.NotEmpty(segments);
      Assert.False(segments[0].Overlaps);
      Assert.All(segments, segment => Assert.InRange(new FileInfo(segment.Path).Length, 1, 25L * 1024 * 1024));
    }
    finally
    {
      Directory.Delete(folder, recursive: true);
    }
  }
}
