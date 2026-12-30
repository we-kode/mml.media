namespace Media.Application.Types.Ai;

/// <summary>
/// State of an AI job, by which the list of jobs is filtered.
/// </summary>
public enum AiJobState
{
  /// <summary>
  /// The job waits for its first attempt.
  /// </summary>
  Waiting = 0,

  /// <summary>
  /// The job is running.
  /// </summary>
  Running = 1,

  /// <summary>
  /// An attempt failed and the job is tried again.
  /// </summary>
  Retrying = 2,

  /// <summary>
  /// The job failed finally.
  /// </summary>
  Failed = 3,
}
