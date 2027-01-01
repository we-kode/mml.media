using Media.API.Contracts.Ai;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System;

namespace Media.API.Services.Ai;

/// <summary>
/// Combines the stored AI jobs with those processed right now.
/// </summary>
public class AiJobService(IAiRepository repository, AiActivity activity, AiSettingsService settings)
{
  /// <summary>
  /// Loads a page of the jobs, oldest first. The running job contains its step and its progress over all steps.
  /// </summary>
  /// <param name="request">Filter and page of the jobs.</param>
  public AiJobs List(AiJobsRequest request)
  {
    var filter = new AiJobFilter
    {
      States = request.States is { Count: > 0 } states ? states : request.FailedOnly ? [AiJobState.Failed] : [],
      Steps = request.Steps ?? [],
      Running = activity.Running,
      Text = request.Filter,
    };
    var jobs = repository.Jobs(filter, Math.Max(request.Skip, 0), Math.Clamp(request.Take, 1, Application.Constants.List.Take));
    foreach (var job in jobs.Items)
    {
      var run = activity.Find(job.RecordId);
      job.Running = run != null;
      if (run != null)
      {
        job.Step = run.Job.Step;
        job.Progress = run.Progress;
      }

      job.Outline = null;
    }

    return jobs;
  }

  /// <summary>
  /// Returns whether a record is processed or waits for its processing.
  /// </summary>
  /// <param name="recordId">The record.</param>
  public bool IsOpen(Guid recordId) => settings.Status().Enabled && (activity.Find(recordId) != null || repository.HasOpenJob(recordId));

  /// <summary>
  /// Removes the job of a record and stops it, if it is running.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <returns>Whether the record had a job.</returns>
  public bool Cancel(Guid recordId)
  {
    var removed = repository.Remove(recordId);
    var running = activity.Cancel(recordId);
    return removed || running;
  }
}
