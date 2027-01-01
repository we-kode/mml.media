using Media.API.HostedServices;
using Media.API.Services.Evaluation;
using Media.API.Services.Livestreaming;
using Media.Application.Constants.Evaluation;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Evaluation;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Evaluation;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Evaluation;

public class StatisticsWorkerTests
{
  private static readonly DateTime Now = new(2026, 6, 10, 12, 5, 0, DateTimeKind.Utc);
  private readonly Mock<IStatisticsRepository> repository = new();
  private readonly Mock<ISettingRepository> settings = new();
  private readonly PlayBuffer buffer = new();
  private readonly ListenerCounter listeners = new();
  private readonly LivestreamStatistics livestreams = new();
  private readonly Mock<ILivestreamReconciler> reconciler = new();
  private readonly Guid livestream = Guid.NewGuid();
  private readonly Guid group = Guid.NewGuid();
  private readonly LivestreamSessions sessions = new(new MediaMtxOptions());

  private readonly List<MediaMtxReader> readers = [];

  private void Listen(string clientId, string sessionId, DateTimeOffset now)
  {
    sessions.Connect(clientId, clientId, false, [group], now);
    Assert.True(sessions.TryAdd(sessionId, "webrtc", livestream, clientId, false, [group], now));
    readers.Add(new MediaMtxReader(MediaMtxReader.WebRtc, sessionId));
    sessions.Check(now, readers,
      new Dictionary<Guid, LivestreamSettings> { [livestream] = new() { RecordId = livestream, Enabled = true, Groups = [new Group(group, "group", false)] } });
  }

  public StatisticsWorkerTests()
  {
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns(string.Empty);
    reconciler.Setup(r => r.Statuses).Returns(new Dictionary<Guid, LivestreamStatus>
    {
      [livestream] = new(LivestreamState.Online, 4, 1),
      [Guid.NewGuid()] = new(LivestreamState.Stopped, 0, 0),
    });
  }

  [Fact]
  public async Task Run_SamplesTheLivestreamsOncePerMinuteAndCountsDifferentClients()
  {
    var worker = new StatisticsWorker(buffer, listeners, livestreams, reconciler.Object, sessions, repository.Object, settings.Object, NullLogger<StatisticsWorker>.Instance);
    var hours = new List<LivestreamHourCounts>();
    var days = new List<LivestreamDayClients>();
    repository.Setup(r => r.AddLivestreamUsage(It.IsAny<IList<LivestreamHourCounts>>(), It.IsAny<IList<LivestreamDayClients>>()))
      .Callback<IList<LivestreamHourCounts>, IList<LivestreamDayClients>>((h, d) =>
      {
        hours.AddRange(h);
        days.AddRange(d);
      })
      .Returns(Task.CompletedTask);
    Listen("a", "1", new DateTimeOffset(Now));

    await worker.Run(Now);
    await worker.Run(Now.AddSeconds(30));
    Listen("b", "2", new DateTimeOffset(Now.AddMinutes(1)));
    Listen("a", "3", new DateTimeOffset(Now.AddMinutes(1)));
    await worker.Run(Now.AddMinutes(1));

    var hour = new DateTime(2026, 6, 10, 12, 0, 0, DateTimeKind.Utc);
    Assert.All(hours, row => Assert.Equal((hour, livestream), (row.HourUtc, row.LivestreamId)));
    Assert.Equal((2, 2, 8L, 2L, 4, 2), (
      hours.Sum(r => r.EnabledMinutes), hours.Sum(r => r.OnlineMinutes), hours.Sum(r => r.ListenerMinutes), hours.Sum(r => r.FallbackMinutes),
      hours.Max(r => r.PeakListeners), hours.Max(r => r.Clients)));
    Assert.Equal([1, 2], days.Select(d => d.Clients));
  }

  [Fact]
  public async Task Run_CountsTheListeningClientsAsActiveAndLivestreamListeners()
  {
    var worker = new StatisticsWorker(buffer, listeners, livestreams, reconciler.Object, sessions, repository.Object, settings.Object, NullLogger<StatisticsWorker>.Instance);
    var counts = new List<ListenerCount>();
    var livestreamCounts = new List<ListenerCount>();
    repository.Setup(r => r.SetListeners(It.IsAny<IList<ListenerCount>>()))
      .Callback<IList<ListenerCount>>(counts.AddRange)
      .Returns(Task.CompletedTask);
    repository.Setup(r => r.SetLivestreamListeners(It.IsAny<IList<ListenerCount>>()))
      .Callback<IList<ListenerCount>>(livestreamCounts.AddRange)
      .Returns(Task.CompletedTask);
    Listen("a", "1", new DateTimeOffset(Now));
    Listen("a", "2", new DateTimeOffset(Now));
    Listen("b", "3", new DateTimeOffset(Now));

    await worker.Run(Now);

    var count = Assert.Single(counts);
    Assert.Equal((2, 2), (count.HourListeners, count.DayListeners));
    var livestreamCount = Assert.Single(livestreamCounts);
    Assert.Equal((2, 2), (livestreamCount.HourListeners, livestreamCount.DayListeners));
  }

  [Fact]
  public void Sample_CountsAClientOnSeveralLivestreamsOnceAsLivestreamListener()
  {
    var other = Guid.NewGuid();

    livestreams.Sample(
      Now,
      new Dictionary<Guid, LivestreamStatus> { [livestream] = new(LivestreamState.Online, 2, 0), [other] = new(LivestreamState.Online, 1, 0) },
      new Dictionary<Guid, IReadOnlyCollection<string>> { [livestream] = ["a", "b"], [other] = ["a"] });

    var count = Assert.Single(livestreams.Listeners.Counts(Now));
    Assert.Equal((2, 2), (count.HourListeners, count.DayListeners));
  }

  [Fact]
  public async Task Run_WithDisabledStatistics_StoresNoLivestreamCounters()
  {
    settings.Setup(s => s.Get(StatisticsSettings.EnabledKey, It.IsAny<string>())).Returns("false");
    var worker = new StatisticsWorker(buffer, listeners, livestreams, reconciler.Object, sessions, repository.Object, settings.Object, NullLogger<StatisticsWorker>.Instance);
    Listen("a", "1", new DateTimeOffset(Now));

    await worker.Run(Now);

    repository.Verify(r => r.AddLivestreamUsage(It.IsAny<IList<LivestreamHourCounts>>(), It.IsAny<IList<LivestreamDayClients>>()), Times.Never);
    repository.Verify(r => r.SetListeners(It.IsAny<IList<ListenerCount>>()), Times.Never);
    repository.Verify(r => r.SetLivestreamListeners(It.IsAny<IList<ListenerCount>>()), Times.Never);
  }

  [Fact]
  public async Task Run_WritesTheBufferedPlaysAndListenersOnce()
  {
    var worker = new StatisticsWorker(buffer, listeners, livestreams, reconciler.Object, sessions, repository.Object, settings.Object, NullLogger<StatisticsWorker>.Instance);
    buffer.Add([new PlayReport { RecordId = Guid.NewGuid(), StartedAt = Now, ListenedSeconds = 30 }]);
    listeners.Add("client", Now);

    await worker.Run(Now);
    await worker.Run(Now.AddMinutes(1));

    repository.Verify(r => r.Add(It.Is<IList<PlayReport>>(p => p.Count == 1)), Times.Once);
    repository.Verify(r => r.SetListeners(It.Is<IList<ListenerCount>>(c => c.Count == 1)), Times.Once);
  }

  [Fact]
  public async Task Run_KeepsPlaysAndListenersWhichCouldNotBeWritten()
  {
    var worker = new StatisticsWorker(buffer, listeners, livestreams, reconciler.Object, sessions, repository.Object, settings.Object, NullLogger<StatisticsWorker>.Instance);
    var play = new PlayReport { RecordId = Guid.NewGuid(), StartedAt = Now, ListenedSeconds = 30 };
    buffer.Add([play]);
    listeners.Add("client", Now);
    repository.SetupSequence(r => r.Add(It.IsAny<IList<PlayReport>>())).ThrowsAsync(new InvalidOperationException()).Returns(Task.CompletedTask);
    repository.SetupSequence(r => r.SetListeners(It.IsAny<IList<ListenerCount>>())).ThrowsAsync(new InvalidOperationException()).Returns(Task.CompletedTask);

    await worker.Run(Now);
    buffer.Add([new PlayReport { RecordId = Guid.NewGuid(), StartedAt = Now, ListenedSeconds = 30 }]);
    await worker.Run(Now.AddMinutes(1));
    await worker.Run(Now.AddMinutes(2));

    repository.Verify(r => r.Add(It.Is<IList<PlayReport>>(p => p.Count == 2 && p[0] == play)), Times.Once);
    repository.Verify(r => r.SetListeners(It.Is<IList<ListenerCount>>(c => c.Count == 1)), Times.Exactly(2));
  }

  [Fact]
  public void Buffer_DropsPlaysAboveTheLimit()
  {
    var plays = Enumerable.Range(0, StatisticsLimits.MaxBufferedPlays + 1)
      .Select(_ => new PlayReport { RecordId = Guid.NewGuid(), StartedAt = Now, ListenedSeconds = 30 })
      .ToList();

    buffer.Add(plays);
    buffer.Return([plays[0]]);

    Assert.Equal(StatisticsLimits.MaxBufferedPlays, buffer.Take().Count);
  }
}
