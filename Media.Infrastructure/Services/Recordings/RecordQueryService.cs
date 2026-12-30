using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Recordings;
using Media.Application.Types.Recordings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Recordings;

public class RecordQueryService(IRecordRepository repository, ISemanticSearch semanticSearch) : IRecordQueryService
{
  private const int MaxUpcoming = 50;

  public RecordAccess Check(Guid id, ClientScope scope) =>
    !repository.Exists(id) ? RecordAccess.NotFound
    : scope.FilterByGroups && !repository.IsInGroup(id, scope.Groups) ? RecordAccess.Denied
    : RecordAccess.Granted;

  public Record Get(Guid id, ClientScope scope)
  {
    var record = repository.GetRecord(id);
    HideGroups([record], scope);
    return record;
  }

  public async Task<Records> List(string? filter, TagFilter tagFilter, ClientScope scope, int skip, int take)
  {
    var records = repository.List(filter, await WithSemanticMatches(tagFilter, filter).ConfigureAwait(false), scope.FilterByGroups, scope.Groups, skip, take);
    HideGroups(records.Items, scope);
    return records;
  }

  public async Task<RecordFolders> ListFolder(string? filter, TagFilter tagFilter, ClientScope scope, int skip, int take) =>
    repository.ListFolder(filter, await WithSemanticMatches(tagFilter, filter).ConfigureAwait(false), scope.FilterByGroups, scope.Groups, skip, take);

  public async Task<Records> Similar(Guid id, ClientScope scope, int take)
  {
    var ids = await semanticSearch.Similar(id, scope.FilterByGroups, scope.Groups, Math.Clamp(take, 1, Application.Constants.List.Take)).ConfigureAwait(false);
    var records = repository.GetRecordsByIds(ids).OrderBy(r => ids.IndexOf(r.RecordId)).ToList();
    HideGroups(records, scope);
    return new Records { TotalCount = records.Count, Items = records };
  }

  public List<Record> ListByChecksums(List<string> checksums, ClientScope scope)
  {
    var records = repository.GetRecords(checksums, scope.Groups);
    HideGroups(records, scope);
    return records;
  }

  public async Task<Record?> Next(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat, bool shuffle) =>
    repository.Next(id, filter, await WithSemanticMatches(tagFilter, filter).ConfigureAwait(false), scope.FilterByGroups, scope.Groups, repeat, shuffle);

  public async Task<Record?> Previous(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat) =>
    repository.Previous(id, filter, await WithSemanticMatches(tagFilter, filter).ConfigureAwait(false), scope.FilterByGroups, scope.Groups, repeat);

  public async Task<IList<Record>> Upcoming(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat, int count) =>
    repository.Upcoming(id, filter, await WithSemanticMatches(tagFilter, filter).ConfigureAwait(false), scope.FilterByGroups, scope.Groups, repeat, Math.Clamp(count, 1, MaxUpcoming));

  private async Task<TagFilter> WithSemanticMatches(TagFilter tagFilter, string? filter)
  {
    tagFilter.SemanticMatches = await semanticSearch.Matches(filter).ConfigureAwait(false);
    return tagFilter;
  }

  private static void HideGroups(IEnumerable<Record> records, ClientScope scope)
  {
    if (scope.IsAdmin)
    {
      return;
    }

    foreach (var record in records)
    {
      record.Groups = [];
    }
  }
}
