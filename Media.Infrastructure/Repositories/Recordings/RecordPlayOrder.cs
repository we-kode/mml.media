using Media.Application.Constants.Recordings;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Recordings;
using Media.Application.Types.Recordings;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Media.Infrastructure.Repositories.Recordings;

/// <summary>
/// Finds the records played one after another in a filtered list.
/// </summary>
internal static class RecordPlayOrder
{
  /// <summary>
  /// Returns the filtered records in the order of the list with the ids of the next and previous record.
  /// </summary>
  /// <param name="context">The database.</param>
  /// <param name="filter">Text in the title or transcript.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="filterByGroups">Whether only records of the groups are returned.</param>
  /// <param name="groups">Ids of the groups of the client.</param>
  internal static IQueryable<DBContext.Models.SeedRecord> Create(ApplicationDBContext context, string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups)
  {
    // Same order as List, so next and previous follow the shown list.
    var byDate = "Cast(rec.date as Date) DESC, rec.date, rec.track_number, rec.record_id";
    var order = tagFilter.Sort switch
    {
      RecordSort.Album => $"(al.album_name IS NULL), al.album_name, rec.album_id, {byDate}",
      RecordSort.Artist => $"(a.name IS NULL), a.name, rec.artist_id, {byDate}",
      RecordSort.Genre => $"(g.name IS NULL), g.name, rec.genre_id, {byDate}",
      RecordSort.Language => $"(rec.language_id IS NULL), array_position({{0}}, rec.language_id), {byDate}",
      _ => byDate,
    };
    var selectQuery = $@"SELECT 
                  rec.*, a.name as artist_name, al.album_name as album_name, g.name as genre_name, l.name as language_name,
                  LEAD(rec.record_id, 1) OVER(ORDER BY {order}) as next_id, 
                  LAG(rec.record_id, 1) OVER(ORDER BY {order}) as previous_id
                  FROM public.records AS rec
                  LEFT JOIN public.artists AS a ON rec.artist_id = a.artist_id
                  LEFT JOIN public.albums AS al ON rec.album_id = al.album_id
                  LEFT JOIN public.genres AS g ON rec.genre_id = g.genre_id
                  LEFT JOIN public.languages AS l ON rec.language_id = l.language_id
                 ";

    var sb = new StringBuilder();
    sb.AppendLine(selectQuery);

    var languageOrder = tagFilter.Sort == RecordSort.Language ? RecordFilterQuery.LanguagesByName(context).ToArray() : null;
    var languages = tagFilter.Languages.Count > 0 ? RecordFilterQuery.WithCombinations(context, tagFilter.Languages) : [];
    var paramCount = languageOrder == null ? 0 : 1;

    var filterGroupsQuery = filterByGroups ? $"WHERE rec.record_id IN (SELECT g1.records_record_id FROM public.groups_records AS g1 WHERE g1.groups_group_id = ANY({{{paramCount++}}}))" : "WHERE TRUE";
    var ilikeFilter = string.IsNullOrEmpty(filter) ? "%%" : $"%{filter}%";
    var filterQuery = string.IsNullOrEmpty(filter)
      ? $"AND rec.title ILIKE {{{paramCount++}}}"
      : $"AND (rec.title ILIKE {{{paramCount++}}} OR EXISTS (SELECT 1 FROM public.record_transcripts AS t WHERE t.record_id = rec.record_id AND t.search_vector @@ websearch_to_tsquery('simple', {{{paramCount++}}})) OR rec.record_id = ANY({{{paramCount++}}}))";


    var filterDateQuery = tagFilter.HasPeriod ? $"AND (('{tagFilter.StartDate!.Value.ToUniversalTime().Date:O}' <= date_trunc('day', rec.date::timestamptz, 'UTC')) AND date_trunc('day', rec.date::timestamptz, 'UTC') <= '{tagFilter.EndDate!.Value.ToUniversalTime().Date:O}')" : string.Empty;
    var filterArtistsQuery = tagFilter.Artists.Count > 0 ? And(FilterNames.Artists, $"rec.artist_id IN ({string.Join(',', tagFilter.Artists.Select(id => $"{{{paramCount++}}}"))})") : string.Empty;
    var filterArtistNamesQuery = tagFilter.ArtistNames.Count > 0 ? And(FilterNames.Artists, $"({string.Join(" OR ", tagFilter.ArtistNames.Select(name => $"a.name ILIKE {{{paramCount++}}}"))})") : string.Empty;
    var filterGenreQuery = tagFilter.Genres.Count > 0 ? And(FilterNames.Genres, $"rec.genre_id IN ({string.Join(',', tagFilter.Genres.Select(id => $"{{{paramCount++}}}"))})") : string.Empty;
    var filterGenreNamesQuery = tagFilter.GenreNames.Count > 0 ? And(FilterNames.Genres, $"({string.Join(" OR ", tagFilter.GenreNames.Select(name => $"g.name ILIKE {{{paramCount++}}}"))})") : string.Empty;
    var filterAlbumQuery = tagFilter.Albums.Count > 0 ? And(FilterNames.Albums, $"rec.album_id IN ({string.Join(',', tagFilter.Albums.Select(id => $"{{{paramCount++}}}"))})") : string.Empty;
    var filterAlbumNamesQuery = tagFilter.AlbumNames.Count > 0 ? And(FilterNames.Albums, $"({string.Join(" OR ", tagFilter.AlbumNames.Select(name => $"al.album_name ILIKE {{{paramCount++}}}"))})") : string.Empty;
    var filterLanguageQuery = languages.Count > 0 ? And(FilterNames.Languages, $"rec.language_id IN ({string.Join(',', languages.Select(id => $"{{{paramCount++}}}"))})") : string.Empty;

    sb.AppendLine(filterGroupsQuery);
    sb.AppendLine(filterQuery);
    sb.AppendLine(filterDateQuery);
    sb.AppendLine(filterArtistsQuery);
    sb.AppendLine(filterArtistNamesQuery);
    sb.AppendLine(filterGenreQuery);
    sb.AppendLine(filterGenreNamesQuery);
    sb.AppendLine(filterAlbumQuery);
    sb.AppendLine(filterAlbumNamesQuery);
    sb.AppendLine(filterLanguageQuery);
    sb.AppendLine($"ORDER BY {order}");

    var args = (object[])[
      ..(languageOrder == null ? Array.Empty<object>() : [languageOrder]),
      ..(filterByGroups ? [groups.Except(tagFilter.ExcludedGroups).ToArray()] : Array.Empty<object>()),
      ilikeFilter,
      ..(string.IsNullOrEmpty(filter) ? Array.Empty<object>() : [filter, tagFilter.SemanticMatches.ToArray()]),
      ..tagFilter.Artists,
      ..tagFilter.ArtistNames.Select(x => $"%{x}%"),
      ..tagFilter.Genres,
      ..tagFilter.GenreNames.Select(x => $"%{x}%"),
      ..tagFilter.Albums,
      ..tagFilter.AlbumNames.Select(x => $"%{x}%"),
      ..languages.Cast<object>()
    ];

    var query = context.SeedRecords.FromSqlRaw(sb.ToString(), args);

    return query;

    // an inverted filter also returns the records without the tag, for which the condition is null
    string And(string name, string condition) => $"AND ({condition}){(tagFilter.IsInverted(name) ? " IS NOT TRUE" : string.Empty)}";
  }

  /// <summary>
  /// Returns a random record or null, if there is none.
  /// </summary>
  /// <param name="query">The records returned by <see cref="Create"/>.</param>
  internal static Record? Random(this IQueryable<DBContext.Models.SeedRecord> query)
  {
    var count = query.Count();
    return count == 0 ? null : ToModel(query.Skip(System.Random.Shared.Next(count)).FirstOrDefault());
  }

  /// <summary>
  /// Returns the record after the played one or null at the end. If the played record does not match the filters anymore, the list starts again.
  /// </summary>
  /// <param name="query">The records returned by <see cref="Create"/>.</param>
  /// <param name="id">The played record.</param>
  /// <param name="repeat">Whether the first record follows the last one.</param>
  internal static Record? After(this IQueryable<DBContext.Models.SeedRecord> query, Guid id, bool repeat)
  {
    var actual = query.FirstOrDefault(rec => rec.RecordId == id);
    return ToModel(actual == null || (actual.NextId == null && repeat)
      ? query.FirstOrDefault(rec => rec.PreviousId == null)
      : query.FirstOrDefault(rec => rec.RecordId == actual.NextId));
  }

  /// <summary>
  /// Returns the record before the played one or null at the start. If the played record does not match the filters anymore, the list starts again.
  /// </summary>
  /// <param name="query">The records returned by <see cref="Create"/>.</param>
  /// <param name="id">The played record.</param>
  /// <param name="repeat">Whether the last record comes before the first one.</param>
  internal static Record? Before(this IQueryable<DBContext.Models.SeedRecord> query, Guid id, bool repeat)
  {
    var actual = query.FirstOrDefault(rec => rec.RecordId == id);
    return ToModel(actual == null ? query.FirstOrDefault(rec => rec.PreviousId == null)
      : actual.PreviousId == null && repeat ? query.FirstOrDefault(rec => rec.NextId == null)
      : query.FirstOrDefault(rec => rec.RecordId == actual.PreviousId));
  }

  /// <summary>
  /// Returns the records played after the played one.
  /// </summary>
  /// <param name="query">The records returned by <see cref="Create"/>.</param>
  /// <param name="id">The played record.</param>
  /// <param name="repeat">Whether the first record follows the last one.</param>
  /// <param name="count">Maximum number of records.</param>
  internal static List<Record> Following(this IQueryable<DBContext.Models.SeedRecord> query, Guid id, bool repeat, int count)
  {
    // follows the same links as After, so the preview matches what is played
    var links = query.Select(r => new { r.RecordId, r.NextId, r.PreviousId }).ToList();
    var next = links.ToDictionary(l => l.RecordId, l => l.NextId);
    var first = links.FirstOrDefault(l => l.PreviousId == null)?.RecordId;
    var current = next.TryGetValue(id, out var following) ? following : first;
    var ids = new List<Guid>();
    while (ids.Count < count)
    {
      if (current == null && repeat && ids.Count > 0)
      {
        current = first;
      }

      if (current is not { } value || value == id || ids.Contains(value))
      {
        break;
      }

      ids.Add(value);
      current = next[value];
    }

    return [.. query.Where(r => ids.Contains(r.RecordId)).AsEnumerable()
      .Select(r => ToModel(r)!)
      .OrderBy(r => ids.IndexOf(r.RecordId))];
  }

  private static Record? ToModel(DBContext.Models.SeedRecord? record)
  {
    if (record == null)
    {
      return null;
    }

    return new Record(
      record.RecordId,
      record.Title,
      record.TrackNumber,
      record.ArtistName,
      record.Date,
      record.Duration,
      record.Bitrate ?? 0,
      null!,
      record.AlbumName ?? "",
      record.GenreName ?? "",
      record.LanguageName.ToLanguageNames(),
      checksum: record.Checksum,
      record.Cover ?? string.Empty
    )
    { AlbumId = record.AlbumId };
  }
}
