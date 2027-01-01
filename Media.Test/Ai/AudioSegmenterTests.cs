using Media.Infrastructure.IO;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AudioSegmenterTests
{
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
      Assert.Equal(0, segments[0].Start);
      Assert.Equal(segments.OrderBy(segment => segment.Start), segments);
      Assert.All(segments, segment => Assert.InRange(new FileInfo(segment.Path).Length, 1, 250L * 1024));
    }
    finally
    {
      Directory.Delete(folder, recursive: true);
    }
  }

  [Fact]
  public void PlanCuts_CutsAtTheQuietestMoment()
  {
    var loudness = Enumerable.Repeat(100d, 500).ToArray();
    loudness[249] = loudness[250] = loudness[251] = 1;
    loudness[100] = 0;

    var parts = AudioSegmenter.PlanCuts(loudness);

    Assert.Equal(2, parts.Count);
    Assert.Equal(25, parts[0].End, 3);
    Assert.Equal((25d, 50d), (Math.Round(parts[1].Start, 3), Math.Round(parts[1].End, 3)));
  }

  [Fact]
  public void PlanCuts_NeverExceedsHalfAMinute()
  {
    var parts = AudioSegmenter.PlanCuts(new double[6000]);

    Assert.All(parts, part => Assert.InRange(part.End - part.Start, 0.1, AudioSegmenter.PartSeconds));
    Assert.Equal(600, parts[^1].End, 3);
  }
}
