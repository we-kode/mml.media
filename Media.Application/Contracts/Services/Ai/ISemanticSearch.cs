using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Finds records by the meaning of their transcripts.
/// </summary>
public interface ISemanticSearch
{
  /// <summary>
  /// Returns the records matching the meaning of the search text, or an empty list if the semantic search is not available.
  /// </summary>
  /// <param name="text">The search text.</param>
  Task<IList<Guid>> Matches(string? text);

  /// <summary>
  /// Returns the records similar to the record, most similar first: versions with the same title, then records whose transcripts
  /// have a similarity of at least <see cref="Models.Ai.AiSettings.SimilarRecordsThreshold"/>, if the semantic search is available.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="filterByGroups">Whether only records of the groups are returned.</param>
  /// <param name="groups">The groups of the client.</param>
  /// <param name="take">The maximum number of records.</param>
  Task<IList<Guid>> Similar(Guid recordId, bool filterByGroups, IList<Guid> groups, int take);
}
