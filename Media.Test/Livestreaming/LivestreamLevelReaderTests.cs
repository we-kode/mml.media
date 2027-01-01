using Media.API.Services.Livestreaming;
using Media.Application.Models;
using Media.Application.Models.Livestreaming;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

public class LivestreamLevelReaderTests
{
  private readonly ConcurrentBag<IReadOnlyList<string>> started = [];

  private LivestreamLevelReader Create() => new(new MediaMtxCredentials(), new MediaMtxOptions(), NullLogger<LivestreamLevelReader>.Instance, async (arguments, output, redact, token) =>
  {
    started.Add(arguments);
    await Task.Delay(Timeout.Infinite, token).ContinueWith(_ => { }, CancellationToken.None);
    return new FfmpegExit(null, false, []);
  });

  [Fact]
  public async Task Analyze_EmitsTwentyValuesPerSecond()
  {
    var reader = Create();
    var levels = new List<LivestreamLevel>();
    reader.Updated += (_, level) => levels.Add(level);
    var samples = Enumerable.Range(0, LivestreamLevelReader.SampleRate).Select(i => (short)(16000 * Math.Sin(2 * Math.PI * 1000 * i / LivestreamLevelReader.SampleRate)));
    using var stream = new MemoryStream([.. samples.SelectMany(BitConverter.GetBytes)]);

    await Assert.ThrowsAsync<EndOfStreamException>(() => reader.Analyze(Guid.NewGuid(), stream, TestContext.Current.CancellationToken));

    Assert.Equal(20, levels.Count);
    Assert.InRange(levels[^1].Level, 0.87f, 0.92f);
  }

  [Fact]
  public async Task Subscribe_ReadsOnceUntilTheGraceTimeAfterTheLastSubscriber()
  {
    var reader = Create();
    var id = Guid.NewGuid();

    var first = reader.Subscribe(id);
    var second = reader.Subscribe(id);
    await Task.Delay(200, TestContext.Current.CancellationToken);
    Assert.Single(started);
    Assert.Contains(started.Single(), a => a.Contains($"/live/{id}"));

    first.Dispose();
    second.Dispose();
    second.Dispose();
    Assert.True(reader.IsReading(id));

    var again = reader.Subscribe(id);
    await Task.Delay(LivestreamLevelReader.Grace + TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    Assert.True(reader.IsReading(id));
    Assert.Single(started);

    again.Dispose();
    await Task.Delay(LivestreamLevelReader.Grace + TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    Assert.False(reader.IsReading(id));
  }
}
