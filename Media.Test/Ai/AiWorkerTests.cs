using Media.API.HostedServices;
using Media.API.Services.Ai;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiWorkerTests
{
  private readonly Mock<IAiSettingsService> settings = new();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<IAiProcessor> processor = new();
  private readonly Mock<IVectorStore> vectors = new();
  private readonly AiActivity activity = new();
  private readonly List<(Guid RecordId, bool TranscribeOnly)> processed = [];
  private readonly Queue<AiJob> transcriptionJobs = new();
  private readonly Queue<AiJob> preparationJobs = new();

  public AiWorkerTests()
  {
    ai.Setup(a => a.NextDue(It.IsAny<DateTime>(), AiJobStep.Transcribe, It.IsAny<AiJobStep>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<bool>()))
      .Returns(() => { lock (transcriptionJobs) { return transcriptionJobs.Count > 0 ? transcriptionJobs.Dequeue() : null; } });
    ai.Setup(a => a.NextDue(It.IsAny<DateTime>(), AiJobStep.Prepare, AiJobStep.Embed, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<bool>()))
      .Returns(() => { lock (preparationJobs) { return preparationJobs.Count > 0 ? preparationJobs.Dequeue() : null; } });
    processor.Setup(p => p.Process(It.IsAny<AiJob>(), It.IsAny<AiConfiguration>(), It.IsAny<bool>(), It.IsAny<IProgress<double>>(), It.IsAny<CancellationToken>()))
      .Callback<AiJob, AiConfiguration, bool, IProgress<double>?, CancellationToken>((job, _, singleStep, _, _) => { lock (processed) { processed.Add((job.RecordId, singleStep)); } })
      .Returns(Task.CompletedTask);
  }

  private AiWorker Create() => new(settings.Object, ai.Object, processor.Object, vectors.Object, Mock.Of<IAiJobScheduler>(), activity, NullLogger<AiWorker>.Instance);

  private async Task WaitFor(int count)
  {
    for (var i = 0; i < 100 && processed.Count < count; i++)
    {
      await Task.Delay(20);
    }
  }

  [Fact]
  public async Task Worker_ProcessesANewJobAtOnceWhenWoken()
  {
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true });
    using var worker = Create();
    await worker.StartAsync(CancellationToken.None);
    await Task.Delay(100, TestContext.Current.CancellationToken);
    var job = new AiJob { RecordId = Guid.NewGuid() };
    lock (transcriptionJobs)
    {
      transcriptionJobs.Enqueue(job);
    }

    activity.JobsChanged();
    await WaitFor(1);
    await worker.StopAsync(CancellationToken.None);

    Assert.Equal([(job.RecordId, false)], processed);
  }

  [Fact]
  public async Task Worker_TranscribesAndPreparesSeparatelyWithParallelProcessing()
  {
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true, ParallelProcessing = true });
    var transcribe = new AiJob { RecordId = Guid.NewGuid() };
    var prepare = new AiJob { RecordId = Guid.NewGuid(), Step = AiJobStep.Prepare };
    transcriptionJobs.Enqueue(transcribe);
    preparationJobs.Enqueue(prepare);
    using var worker = Create();

    await worker.StartAsync(CancellationToken.None);
    await WaitFor(2);
    await worker.StopAsync(CancellationToken.None);

    Assert.Contains((transcribe.RecordId, true), processed);
    Assert.Contains((prepare.RecordId, false), processed);
  }

  [Fact]
  public async Task Worker_ProcessesSingleStepsInOrderOfTheStepsWithStagedProcessing()
  {
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true, StagedProcessing = true });
    var job = new AiJob { RecordId = Guid.NewGuid() };
    transcriptionJobs.Enqueue(job);
    using var worker = Create();

    await worker.StartAsync(CancellationToken.None);
    await WaitFor(1);
    await worker.StopAsync(CancellationToken.None);

    Assert.Equal([(job.RecordId, true)], processed);
    ai.Verify(a => a.NextDue(It.IsAny<DateTime>(), AiJobStep.Transcribe, AiJobStep.Embed, It.IsAny<IReadOnlyCollection<Guid>>(), true), Times.AtLeastOnce);
  }
}
