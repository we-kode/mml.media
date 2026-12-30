using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.Ai;

/// <summary>
/// Stores the embeddings of transcripts in the database extension pgvector. Without the extension nothing is stored or found.
/// </summary>
public interface IVectorStore
{
  /// <summary>
  /// Whether the database supports embeddings.
  /// </summary>
  bool IsAvailable { get; }

  /// <summary>
  /// Creates the extension and the table of the embeddings, if the database offers the extension.
  /// </summary>
  Task Ensure();

  /// <summary>
  /// Replaces the embeddings of a record.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="model">The embedding model.</param>
  /// <param name="chunks">The embedded chunks of the transcript with their vectors.</param>
  Task Replace(Guid recordId, string model, IList<(string Content, float[] Vector)> chunks);

  /// <summary>
  /// Returns the records with chunks similar to the vector, most similar first.
  /// </summary>
  /// <param name="vector">The vector of the search text.</param>
  /// <param name="model">The embedding model of the vector.</param>
  /// <param name="minSimilarity">The minimum cosine similarity.</param>
  /// <param name="take">The maximum number of records.</param>
  Task<IList<Guid>> Search(float[] vector, string model, double minSimilarity, int take);

  /// <summary>
  /// Returns the records whose transcripts are similar to the transcript of the record, most similar first.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="model">The embedding model.</param>
  /// <param name="minSimilarity">The minimum cosine similarity.</param>
  /// <param name="take">The maximum number of records.</param>
  Task<IList<Guid>> Similar(Guid recordId, string model, double minSimilarity, int take);

  /// <summary>
  /// Removes all embeddings, e.g. after the embedding model changed.
  /// </summary>
  Task Clear();

  /// <summary>
  /// Returns the records with transcript and without job, which have no embeddings of the model.
  /// </summary>
  /// <param name="model">The embedding model.</param>
  Task<IList<Guid>> Missing(string model);
}
