using Media.Application.Models.Ai;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Processes the AI jobs of records.
/// </summary>
public interface IAiProcessor
{
  /// <summary>
  /// Runs the remaining steps of the job. The progress is stored after every step, so a failed job continues with the failed step.
  /// </summary>
  /// <param name="job">The job.</param>
  /// <param name="configuration">The current settings.</param>
  /// <param name="singleStep">Whether only the next step is processed, so the following steps are processed separately.</param>
  /// <param name="progress">Receives the progress of the current step from 0 to 1 or null.</param>
  /// <param name="cancellationToken">Cancels the processing.</param>
  Task Process(AiJob job, AiConfiguration configuration, bool singleStep, IProgress<double>? progress, CancellationToken cancellationToken);
}
