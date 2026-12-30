using Media.API.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System.Threading;
using Xunit;

namespace Media.Test.Ai;

public class AiRunTests
{
  [Fact]
  public void Progress_CountsEveryStepTheSame()
  {
    var job = new AiJob { Step = AiJobStep.Transcribe };
    using var run = new AiRun(job, CancellationToken.None);

    run.Report(0.5);
    Assert.Equal(0.125, run.Progress, 3);

    job.Step = AiJobStep.Prepare;
    run.Report(0);
    Assert.Equal(0.25, run.Progress, 3);

    job.Step = AiJobStep.Embed;
    run.Report(1);
    Assert.Equal(1, run.Progress, 3);
  }

  [Fact]
  public void Progress_SkippedStepsCountAsDoneAndNeverGoesBack()
  {
    var job = new AiJob { Step = AiJobStep.Transcribe };
    using var run = new AiRun(job, CancellationToken.None);

    run.Report(0.8);
    job.Step = AiJobStep.Embed;
    run.Report(0);
    Assert.Equal(0.75, run.Progress, 3);

    run.Report(-1);
    Assert.Equal(0.75, run.Progress, 3);
  }

  [Fact]
  public void Progress_StartsWithTheStepOfTheJob()
  {
    using var run = new AiRun(new AiJob { Step = AiJobStep.Title }, CancellationToken.None);

    Assert.Equal(0.5, run.Progress, 3);
  }
}
