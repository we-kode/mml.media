using Media.Application.Constants.Recordings;
using Media.Application.Extensions;
using Media.Infrastructure.IO;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Recordings;

/// <summary>
/// Converts generated files with the local ffmpeg. The tests are skipped, if ffmpeg is not installed.
/// </summary>
public sealed class AudioConverterTests : IDisposable
{
  private readonly string folder = TestEnvironment.CreateTempFolder();
  private readonly AudioConverter converter = new();

  public static TheoryData<string> Formats => [.. AudioFormats.Extensions];

  public void Dispose() => Directory.Delete(folder, true);

  private async Task<string> Generate(string extension, params string[] arguments)
  {
    var path = Path.Combine(folder, $"tone.{extension}");
    var start = new ProcessStartInfo("ffmpeg", ["-loglevel", "error", "-f", "lavfi", "-i", "sine=duration=2", "-ac", "2", .. arguments, "-metadata", "title=Größe", "-metadata", "artist=Choir",
      "-metadata", "album=Album", "-metadata", "genre=Song", "-metadata", "track=3/9", "-metadata", "language=Deutsch", "-y", path]);
    try
    {
      using var process = Process.Start(start)!;
      await process.WaitForExitAsync(TestContext.Current.CancellationToken);
      Assert.Equal(0, process.ExitCode);
    }
    catch (Win32Exception)
    {
      Assert.Skip("ffmpeg is not installed.");
    }

    return path;
  }

  [Theory]
  [MemberData(nameof(Formats))]
  public async Task AllFormatsAreReadAndConverted(string extension)
  {
    var path = await Generate(extension, extension is "aif" or "aiff" ? ["-write_id3v2", "1"] : extension == "m4b" ? ["-f", "mp4"] : []);

    var probe = await converter.Probe(path, CancellationToken.None);
    Assert.NotNull(probe);
    using (var file = TagLib.File.Create(path))
    {
      var tags = file.RecordTags(probe);
      Assert.Equal(("Größe", "Choir", "Album", "Song", 3), (tags.Title, tags.Artist, tags.Album, tags.Genre, tags.TrackNumber));
      if (extension is "mp3" or "flac" or "ogg" or "opus" or "aif" or "aiff")
      {
        Assert.Equal("Deutsch", tags.Language);
      }
    }

    var output = Path.Combine(folder, "output");
    await converter.ToMp3(path, output, 96, CancellationToken.None);

    var converted = (await converter.Probe(output, CancellationToken.None))!;
    Assert.Equal("mp3", converted.Codec);
    Assert.Equal(96, converted.BitRateKbs);
    Assert.InRange(converted.Duration.TotalSeconds, 1.9, 2.1);
    Assert.DoesNotContain("title", converted.Tags.Keys, StringComparer.OrdinalIgnoreCase);
  }

  [Fact]
  public async Task HighResolutionSurroundSoundIsConverted()
  {
    var path = await Generate("wav", "-ac", "6", "-ar", "96000", "-c:a", "pcm_s24le");
    var output = Path.Combine(folder, "output");

    await converter.ToMp3(path, output, 500, CancellationToken.None);

    Assert.Equal(320, (await converter.Probe(output, CancellationToken.None))!.BitRateKbs);
  }

  [Theory]
  [InlineData("a.wav", "no audio")]
  [InlineData("a.wav", "#EXTM3U\n#EXTINF:1,\nfile:///etc/passwd\n")]
  [InlineData("a.mp4", "ffconcat version 1.0\nfile '/etc/passwd'\n")]
  public async Task Probe_RejectsOtherContent(string name, string content)
  {
    await Generate("wav");
    var path = Path.Combine(folder, name);
    await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);

    Assert.Null(await converter.Probe(path, CancellationToken.None));
    await Assert.ThrowsAsync<IOException>(() => converter.ToMp3(path, Path.Combine(folder, "output"), 96, CancellationToken.None));
  }
}
