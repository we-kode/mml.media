using System;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Changes the transcripts of records.
/// </summary>
public interface ITranscriptService
{
  /// <summary>
  /// Stores the transcript entered by an admin, which the automatic processing never replaces, and refreshes its embeddings.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="rawText">The transcribed text.</param>
  /// <param name="preparedText">The text prepared for reading.</param>
  void Save(Guid recordId, string rawText, string? preparedText);
}
