using Media.Application.Constants;
using Media.Application.Constants.Recordings;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Extensions;
using Media.Application.Types.Backup;
using Media.Application.Types.Federation;
using Media.DBContext;
using Media.Infrastructure.Repositories.Backup;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Infrastructure.Repositories.Recordings;

/// <summary>
/// Filters records by text, tags, groups and states.
/// </summary>
internal static class RecordFilterQuery
{
  /// <summary>
  /// Returns the records matching all filters.
  /// </summary>
  /// <param name="context">The database.</param>
  /// <param name="filter">Text in the title or transcript.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="filterByGroups">Whether only records of the groups are returned.</param>
  /// <param name="groups">Ids of the groups of the client.</param>
  internal static IQueryable<DBContext.Models.Record> Create(ApplicationDBContext context, string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups)
  {
    var query = context.Records.WithTags().Where(rec => string.IsNullOrEmpty(filter)
      || EF.Functions.ILike(rec.Title, $"%{filter}%")
      || (rec.Transcript != null && rec.Transcript.SearchVector.Matches(EF.Functions.WebSearchToTsQuery("simple", filter)))
      || tagFilter.SemanticMatches.Contains(rec.RecordId));

    if (filterByGroups)
    {
      var visible = groups.Except(tagFilter.ExcludedGroups).ToList();
      query = query.Where(rec => rec.Groups.Any(g => visible.Contains(g.GroupId)));
    }

    if (tagFilter.Groups.Count > 0)
    {
      query = query.Where(tagFilter.IsInverted(FilterNames.Groups), rec => rec.Groups.Any(g => tagFilter.Groups.Contains(g.GroupId)));
    }

    if (tagFilter.Unassigned)
    {
      query = query.Where(rec => !rec.Groups.Any());
    }

    if (tagFilter.Instances.Count > 0)
    {
      query = query.Where(tagFilter.IsInverted(FilterNames.Instances), rec => tagFilter.Instances.Contains(rec.OwnerInstance));
    }

    if (tagFilter.BackupStates.Count > 0)
    {
      var includesNone = tagFilter.BackupStates.Contains(RecordBackupState.None);
      var linked = SqlBackupRepository.InState(context, tagFilter.BackupStates);
      query = query.Where(tagFilter.IsInverted(FilterNames.BackupStates), rec => (includesNone && rec.Backup == null) || linked.Contains(rec.RecordId));
    }

    if (tagFilter.SyncStates.Count > 0)
    {
      // the states are evaluated in the same order as in the list: problem, pending, received, sent and none.
      var instance = Env.INSTANCE;
      var states = tagFilter.SyncStates;
      var outgoing = (int)SyncDirection.Outgoing;
      var push = (int)FederationJobType.PushRecord;
      query = query.Where(tagFilter.IsInverted(FilterNames.SyncStates), rec =>
        (states.Contains(RecordSyncState.Problem)
          && context.FederationJobs.Any(j => j.RecordId == rec.RecordId && (j.Failed || j.LastError != null)))
        || (!context.FederationJobs.Any(j => j.RecordId == rec.RecordId && (j.Failed || j.LastError != null))
          && states.Contains(RecordSyncState.Pending)
          && context.FederationJobs.Any(j => j.RecordId == rec.RecordId && !j.Failed && j.Type == push))
        || (!context.FederationJobs.Any(j => j.RecordId == rec.RecordId && (j.Failed || j.LastError != null || j.Type == push))
          && ((states.Contains(RecordSyncState.Received) && rec.OwnerInstance != instance)
            || (states.Contains(RecordSyncState.Sent) && rec.OwnerInstance == instance
              && context.FederationRecordLinks.Any(l => l.LocalRecordId == rec.RecordId && l.Direction == outgoing))
            || (states.Contains(RecordSyncState.None) && rec.OwnerInstance == instance
              && !context.FederationRecordLinks.Any(l => l.LocalRecordId == rec.RecordId && l.Direction == outgoing)))));
    }

    if (tagFilter.Artists.Count > 0)
    {
      query = query.Where(tagFilter.IsInverted(FilterNames.Artists), rec => rec.ArtistId.HasValue && tagFilter.Artists.Contains(rec.ArtistId.Value));
    }

    if (tagFilter.ArtistNames.Count > 0)
    {
      var artistNames = Contains(tagFilter.ArtistNames);
      query = query.Where(tagFilter.IsInverted(FilterNames.Artists), rec => rec.Artist != null && artistNames.Any(a => EF.Functions.ILike(rec.Artist.Name, a)));
    }

    if (tagFilter.Genres.Count > 0)
    {
      query = query.Where(tagFilter.IsInverted(FilterNames.Genres), rec => rec.GenreId.HasValue && tagFilter.Genres.Contains(rec.GenreId.Value));
    }

    if (tagFilter.GenreNames.Count > 0)
    {
      var genreNames = Contains(tagFilter.GenreNames);
      query = query.Where(tagFilter.IsInverted(FilterNames.Genres), rec => rec.Genre != null && genreNames.Any(g => EF.Functions.ILike(rec.Genre.Name, g)));
    }

    if (tagFilter.Albums.Count > 0)
    {
      query = query.Where(tagFilter.IsInverted(FilterNames.Albums), rec => rec.AlbumId.HasValue && tagFilter.Albums.Contains(rec.AlbumId.Value));
    }

    if (tagFilter.AlbumNames.Count > 0)
    {
      var albumNames = Contains(tagFilter.AlbumNames);
      query = query.Where(tagFilter.IsInverted(FilterNames.Albums), rec => rec.Album != null && albumNames.Any(a => EF.Functions.ILike(rec.Album.AlbumName, a)));
    }

    if (tagFilter.Covers.Count > 0)
    {
      query = query.Where(rec => rec.Cover != null && tagFilter.Covers.Contains(rec.Cover));
    }

    if (tagFilter.Languages.Count > 0)
    {
      var languages = WithCombinations(context, tagFilter.Languages);
      query = query.Where(tagFilter.IsInverted(FilterNames.Languages), rec => rec.LanguageId.HasValue && languages.Contains(rec.LanguageId.Value));
    }

    if (tagFilter.HasPeriod)
    {
      query = query.Where(rec => tagFilter.StartDate!.Value.ToUniversalTime().Date <= rec.Date.ToUniversalTime().Date && rec.Date.ToUniversalTime().Date <= tagFilter.EndDate!.Value.ToUniversalTime().Date);
    }

    return query;
  }

  /// <summary>
  /// Returns the languages and all combinations like de/ru containing one of them. A combination only matches itself.
  /// </summary>
  /// <param name="context">The database.</param>
  /// <param name="languages">Ids of the languages.</param>
  internal static List<Guid> WithCombinations(ApplicationDBContext context, IList<Guid> languages)
  {
    var rows = context.Languages.Select(lang => new { lang.LanguageId, lang.Name }).ToList();
    var names = rows.Where(lang => languages.Contains(lang.LanguageId)).Select(lang => lang.Name).ToHashSet();
    return [.. languages.Union(rows.Where(lang => lang.Name.SplitLanguages().Any(names.Contains)).Select(lang => lang.LanguageId))];
  }

  /// <summary>
  /// Returns the ids of the languages in the order of their names.
  /// </summary>
  /// <param name="context">The database.</param>
  internal static List<Guid> LanguagesByName(ApplicationDBContext context) =>
    [.. context.Languages.Select(lang => new { lang.LanguageId, lang.Name })
      .AsEnumerable()
      .OrderBy(lang => lang.Name.ToLanguageNames(), StringComparer.InvariantCultureIgnoreCase)
      .ThenBy(lang => lang.LanguageId)
      .Select(lang => lang.LanguageId)];

  // patterns matching names, which contain one of the values; computed before the query, since the database cannot format strings
  private static string[] Contains(IEnumerable<string> values) => [.. values.Select(value => $"%{value}%")];
}
