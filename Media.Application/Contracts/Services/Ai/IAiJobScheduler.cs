using System;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Schedules the AI processing of records.
/// </summary>
public interface IAiJobScheduler
{
  /// <summary>
  /// Creates a job for the record, if the AI processing is enabled, the genre of the record is transcribed and the record has no transcript yet.
  /// </summary>
  /// <param name="recordId">The record.</param>
  void Schedule(Guid recordId);

  /// <summary>
  /// Creates embedding jobs for all transcribed records without embeddings of the configured embedding model,
  /// e.g. after the model changed or the database got pgvector. Does nothing without embedding API or pgvector.
  /// </summary>
  /// <returns>The number of created jobs.</returns>
  Task<int> ScheduleMissingEmbeddings();
}
