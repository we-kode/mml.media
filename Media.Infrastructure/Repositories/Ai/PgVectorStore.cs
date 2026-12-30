using Media.Application.Contracts.Repositories.Ai;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Repositories.Ai;

/// <summary>
/// Stores embeddings with the PostgreSQL extension pgvector. The table is not part of the EF model, so the migrations also run without the extension.
/// </summary>
public class PgVectorStore(Func<ApplicationDBContext> contextFactory, ILogger<PgVectorStore> logger) : IVectorStore
{
  private const string CreateTable = """
    CREATE EXTENSION IF NOT EXISTS vector;
    CREATE TABLE IF NOT EXISTS public.record_embeddings (
      record_id uuid NOT NULL REFERENCES public.records (record_id) ON DELETE CASCADE,
      chunk_index integer NOT NULL,
      model text NOT NULL,
      content text NOT NULL,
      embedding vector NOT NULL,
      PRIMARY KEY (record_id, chunk_index));
    """;

  public bool IsAvailable { get; private set; }

  public async Task Ensure()
  {
    using var context = contextFactory();
    if (!context.Database.IsRelational()
      || !await context.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\" FROM pg_available_extensions WHERE name = 'vector'").AnyAsync().ConfigureAwait(false))
    {
      logger.LogWarning("The database offers no extension 'vector' (pgvector), the semantic search is not available.");
      IsAvailable = false;
      return;
    }

    try
    {
      await context.Database.ExecuteSqlRawAsync(CreateTable).ConfigureAwait(false);
      IsAvailable = true;
    }
    catch (PostgresException e)
    {
      logger.LogWarning("The extension 'vector' (pgvector) could not be enabled, the semantic search is not available. "
        + "Enable it once as database superuser with 'CREATE EXTENSION vector;' in the media database: {Error}", e.MessageText);
      IsAvailable = false;
    }
  }

  public async Task Replace(Guid recordId, string model, IList<(string Content, float[] Vector)> chunks)
  {
    if (!IsAvailable)
    {
      return;
    }

    using var context = contextFactory();
    var strategy = context.Database.CreateExecutionStrategy();
    await strategy.ExecuteAsync(async () =>
    {
      using var transaction = await context.Database.BeginTransactionAsync().ConfigureAwait(false);
      await context.Database.ExecuteSqlAsync($"DELETE FROM public.record_embeddings WHERE record_id = {recordId}").ConfigureAwait(false);
      for (var index = 0; index < chunks.Count; index++)
      {
        var vector = Literal(chunks[index].Vector);
        await context.Database.ExecuteSqlAsync(
          $"INSERT INTO public.record_embeddings (record_id, chunk_index, model, content, embedding) VALUES ({recordId}, {index}, {model}, {chunks[index].Content}, {vector}::vector)")
          .ConfigureAwait(false);
      }

      await transaction.CommitAsync().ConfigureAwait(false);
    }).ConfigureAwait(false);
  }

  public async Task<IList<Guid>> Search(float[] vector, string model, double minSimilarity, int take)
  {
    if (!IsAvailable)
    {
      return [];
    }

    using var context = contextFactory();
    var literal = Literal(vector);
    var maxDistance = 1 - minSimilarity;
    return await context.Database.SqlQuery<Guid>($"""
      SELECT hits.record_id AS "Value" FROM (
        SELECT record_id, MIN(embedding <=> {literal}::vector) AS distance
        FROM public.record_embeddings WHERE model = {model} GROUP BY record_id) AS hits
      WHERE hits.distance <= {maxDistance}
      ORDER BY hits.distance
      LIMIT {take}
      """).ToListAsync().ConfigureAwait(false);
  }

  public async Task<IList<Guid>> Similar(Guid recordId, string model, double minSimilarity, int take)
  {
    if (!IsAvailable)
    {
      return [];
    }

    using var context = contextFactory();
    var maxDistance = 1 - minSimilarity;
    return await context.Database.SqlQuery<Guid>($"""
      WITH target AS (
        SELECT AVG(embedding) AS centroid FROM public.record_embeddings WHERE record_id = {recordId} AND model = {model}),
      others AS (
        SELECT record_id, AVG(embedding) AS centroid FROM public.record_embeddings
        WHERE model = {model} AND record_id <> {recordId} GROUP BY record_id)
      SELECT others.record_id AS "Value" FROM others, target
      WHERE target.centroid IS NOT NULL AND (others.centroid <=> target.centroid) <= {maxDistance}
      ORDER BY others.centroid <=> target.centroid
      LIMIT {take}
      """).ToListAsync().ConfigureAwait(false);
  }

  public async Task Clear()
  {
    if (!IsAvailable)
    {
      return;
    }

    using var context = contextFactory();
    await context.Database.ExecuteSqlRawAsync("TRUNCATE public.record_embeddings").ConfigureAwait(false);
  }

  public async Task<IList<Guid>> Missing(string model)
  {
    if (!IsAvailable)
    {
      return [];
    }

    using var context = contextFactory();
    return await context.Database.SqlQuery<Guid>($"""
      SELECT t.record_id AS "Value" FROM public.record_transcripts AS t
      WHERE NOT EXISTS (SELECT 1 FROM public.ai_jobs AS j WHERE j.record_id = t.record_id)
        AND NOT EXISTS (SELECT 1 FROM public.record_embeddings AS e WHERE e.record_id = t.record_id AND e.model = {model})
      """).ToListAsync().ConfigureAwait(false);
  }

  private static string Literal(float[] vector) => $"[{string.Join(',', vector.Select(v => v.ToString("R", CultureInfo.InvariantCulture)))}]";
}
