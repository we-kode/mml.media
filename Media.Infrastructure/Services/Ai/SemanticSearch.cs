using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Extensions;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Ai;

/// <summary>
/// Finds records by embeddings. Vectors of search texts are cached for some minutes, because every page of a search repeats the text.
/// A failing embedding API never fails the search, it only finds nothing semantically, and is not asked again for a minute.
/// </summary>
public class SemanticSearch(
  IAiSettingsService settingsService,
  IAiClient client,
  IVectorStore vectorStore,
  IRecordRepository recordRepository,
  IMemoryCache cache,
  ILogger<SemanticSearch> logger) : ISemanticSearch
{
  /// <summary>Maximum number of records found semantically.</summary>
  public const int MaxMatches = 50;

  /// <summary>Minimum number of words of a search text searched semantically. Single words are found by the full-text search.</summary>
  public const int MinWords = 2;

  /// <summary>Maximum length of a search text searched semantically.</summary>
  public const int MaxTextLength = 1000;

  private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
  private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);
  private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromMinutes(1);

  public async Task<IList<Guid>> Matches(string? text)
  {
    var query = text?.Trim() ?? string.Empty;
    if (query.Length > MaxTextLength || query.WordCount() < MinWords || Available() is not { } configuration)
    {
      return [];
    }

    var failure = ("ai-search-failed", configuration.Embedding.Url, configuration.Embedding.Model);
    if (cache.TryGetValue(failure, out _))
    {
      return [];
    }

    try
    {
      var vector = await cache.GetOrCreateAsync(("ai-search", configuration.Embedding.Url, configuration.Embedding.Model, query), async entry =>
      {
        entry.AbsoluteExpirationRelativeToNow = CacheDuration;
        using var timeout = new CancellationTokenSource(Timeout);
        return (await client.Embed(configuration.Embedding, [query], timeout.Token).ConfigureAwait(false))[0];
      }).ConfigureAwait(false);
      return await vectorStore.Search(vector!, configuration.Embedding.Model, configuration.SemanticThreshold, MaxMatches).ConfigureAwait(false);
    }
    catch (Exception e) when (e is AiRequestException or HttpRequestException or OperationCanceledException)
    {
      logger.LogWarning("The semantic search failed and is paused for a minute: {Error}", e.Message);
      cache.Set(failure, true, PauseAfterFailure);
      return [];
    }
  }

  public async Task<IList<Guid>> Similar(Guid recordId, bool filterByGroups, IList<Guid> groups, int take)
  {
    var titles = recordRepository.Titles(filterByGroups, groups);
    var normalized = titles.FirstOrDefault(t => t.Id == recordId).Title?.NormalizedTitle();
    var sameTitle = titles.Where(t => t.Id != recordId && t.Title.NormalizedTitle() == normalized).Select(t => t.Id);
    var visible = titles.Select(t => t.Id).ToHashSet();
    var configuration = Available();
    var similar = configuration == null
      ? []
      : await vectorStore.Similar(recordId, configuration.Embedding.Model, AiSettings.SimilarRecordsThreshold, take).ConfigureAwait(false);
    return [.. sameTitle.Concat(similar.Where(visible.Contains)).Where(other => other != recordId).Distinct().Take(take)];
  }

  private AiConfiguration? Available()
  {
    if (!vectorStore.IsAvailable)
    {
      return null;
    }

    var configuration = settingsService.Current();
    return configuration.Enabled && configuration.Embedding.IsConfigured ? configuration : null;
  }
}
