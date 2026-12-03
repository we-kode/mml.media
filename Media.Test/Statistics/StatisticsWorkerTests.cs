using Media.API.HostedServices;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Models.Statistics;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Statistics;

public class StatisticsWorkerTests
{
  private static readonly DateTime Now = new(2026, 6, 10, 12, 5, 0, DateTimeKind.Utc);
  private readonly Mock<IStatisticsRepository> repository = new();
  private readonly Mock<ISettingRepository> settings = new();
  private readonly PlayBuffer buffer = new();
  private readonly ListenerCounter listeners = new();

  public StatisticsWorkerTests() =>
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns(string.Empty);

  [Fact]
  public async Task Run_WritesTheBufferedPlaysAndListenersOnce()
  {
    var worker = new StatisticsWorker(buffer, listeners, repository.Object, settings.Object);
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
    var worker = new StatisticsWorker(buffer, listeners, repository.Object, settings.Object);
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
