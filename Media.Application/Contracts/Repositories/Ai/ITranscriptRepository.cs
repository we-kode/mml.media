using Media.Application.Models.Ai;
using System;

namespace Media.Application.Contracts.Repositories.Ai;

/// <summary>
/// Stores the transcripts of records.
/// </summary>
public interface ITranscriptRepository
{
  /// <summary>
  /// Returns the transcript of the record or null.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Transcript? Get(Guid recordId);

  /// <summary>
  /// Creates or replaces the transcript of a record. A transcript changed by an admin is only replaced by another change of an admin or if forced.
  /// </summary>
  /// <param name="transcript">The transcript.</param>
  /// <param name="edited">Whether an admin changed the transcript.</param>
  /// <param name="force">Whether a transcript changed by an admin is replaced by the automatic processing.</param>
  /// <returns>False if the transcript was not replaced, because an admin changed it.</returns>
  bool Save(Transcript transcript, bool edited, bool force = false);
}
