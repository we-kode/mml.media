using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.Application.Types.Federation;
using Media.Application.Types.Recordings;
using Media.DBContext;
using Media.Infrastructure.Repositories.Backup;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Transactions;

namespace Media.Infrastructure.Repositories.Recordings;

public class SqlRecordsRepository(Func<ApplicationDBContext> contextFactory, IGroupRepository groupRepository) : IRecordRepository
{

  public bool IsIndexed(string checksum)
  {
    using var context = contextFactory();
    return context.Records.Any(record => record.Checksum == checksum);
  }

  public Records List(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip = Application.Constants.List.Skip, int take = Application.Constants.List.Take)
  {
    using var context = contextFactory();
    var query = CreateFilterQuery(context, filter, tagFilter, filterByGroups, tagFilter.StartDate.HasValue && tagFilter.EndDate.HasValue && tagFilter.EndDate >= tagFilter.StartDate, groups);

    var languageOrder = tagFilter.Sort == RecordSort.Language ? LanguagesByName(context) : [];
    var ordered = tagFilter.Sort switch
    {
      RecordSort.Album => query.OrderBy(rec => rec.Album == null).ThenBy(rec => rec.Album!.AlbumName).ThenBy(rec => rec.AlbumId)
        .ThenByDescending(rec => rec.Date.Date).ThenBy(rec => rec.Date),
      RecordSort.Artist => query.OrderBy(rec => rec.Artist == null).ThenBy(rec => rec.Artist!.Name).ThenBy(rec => rec.ArtistId)
        .ThenByDescending(rec => rec.Date.Date).ThenBy(rec => rec.Date),
      RecordSort.Genre => query.OrderBy(rec => rec.Genre == null).ThenBy(rec => rec.Genre!.Name).ThenBy(rec => rec.GenreId)
        .ThenByDescending(rec => rec.Date.Date).ThenBy(rec => rec.Date),
      RecordSort.Language => query.OrderBy(rec => rec.LanguageId == null).ThenBy(rec => languageOrder.IndexOf(rec.LanguageId!.Value))
        .ThenByDescending(rec => rec.Date.Date).ThenBy(rec => rec.Date),
      _ => query.OrderByDescending(rec => rec.Date.Date).ThenBy(rec => rec.Date),
    };
    query = ordered.ThenBy(rec => rec.TrackNumber).ThenBy(rec => rec.RecordId);

    var count = query.Count();
    var records = query
      .Skip(skip)
      .Take(take)
      .Select(rec => MapModel(rec))
      .ToList();
    SetSyncStates(context, records);
    SetTranscriptStates(context, records);

    return new Records
    {
      TotalCount = count,
      Items = records
    };
  }

  private static void SetTranscriptStates(ApplicationDBContext context, IList<Record> records)
  {
    var ids = records.Select(r => r.RecordId).ToList();
    var transcribed = context.RecordTranscripts.Where(t => ids.Contains(t.RecordId)).Select(t => t.RecordId).ToHashSet();
    foreach (var record in records)
    {
      record.HasTranscript = transcribed.Contains(record.RecordId);
    }
  }

  private static void SetSyncStates(ApplicationDBContext context, IList<Record> records)
  {
    var ids = records.Select(r => r.RecordId).ToList();
    var sent = context.FederationRecordLinks
      .Where(l => l.Direction == (int)SyncDirection.Outgoing && ids.Contains(l.LocalRecordId))
      .Select(l => l.LocalRecordId)
      .ToHashSet();
    var problems = context.FederationJobs
      .Where(j => j.RecordId.HasValue && ids.Contains(j.RecordId.Value) && (j.Failed || j.LastError != null))
      .Select(j => j.RecordId!.Value)
      .ToHashSet();
    var pending = context.FederationJobs
      .Where(j => j.RecordId.HasValue && ids.Contains(j.RecordId.Value) && !j.Failed && j.Type == (int)FederationJobType.PushRecord)
      .Select(j => j.RecordId!.Value)
      .ToHashSet();

    foreach (var record in records)
    {
      record.SyncState = problems.Contains(record.RecordId) ? RecordSyncState.Problem
        : pending.Contains(record.RecordId) ? RecordSyncState.Pending
        : record.OwnerInstance != Env.INSTANCE ? RecordSyncState.Received
        : sent.Contains(record.RecordId) ? RecordSyncState.Sent
        : RecordSyncState.None;
    }
  }

  public RecordFolders ListFolder(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip, int take)
  {
    using var context = contextFactory();
    var dateFilterSet = tagFilter.StartDate.HasValue && tagFilter.EndDate.HasValue && tagFilter.EndDate >= tagFilter.StartDate;
    var query = CreateFilterQuery(context, filter, tagFilter, filterByGroups, dateFilterSet, groups);

    var isYearFilter = !dateFilterSet;
    var isMonthFilter = dateFilterSet && tagFilter.StartDate!.Value.Year == tagFilter.EndDate!.Value.Year && tagFilter.StartDate!.Value.Month != tagFilter.EndDate!.Value.Month;
    var isDayFilter = dateFilterSet && tagFilter.StartDate!.Value.Month == tagFilter.EndDate!.Value.Month;

    var groupedQuery = query
      .GroupBy(rec => isYearFilter ? rec.Date.Year : isMonthFilter ? rec.Date.Month : rec.Date.Day)
      .OrderByDescending(rec => rec.Key);

    var count = groupedQuery.Count();
    var folders = groupedQuery
      .Skip(skip)
      .Take(take)
      .Select(rec => new RecordFolder
      {
        Year = isYearFilter ? rec.Key : tagFilter.StartDate!.Value.Year,
        Month = isMonthFilter ? rec.Key : isDayFilter ? tagFilter.StartDate!.Value.Month : null,
        Day = isDayFilter ? rec.Key : null,
      })
      .ToList();

    return new RecordFolders
    {
      TotalCount = count,
      Items = folders
    };
  }

  private static IQueryable<DBContext.Models.Record> CreateFilterQuery(ApplicationDBContext context, string? filter, TagFilter tagFilter, bool filterByGroups, bool filterByDate, IList<Guid> groups)
  {
    var query = context.Records
     .Include(rec => rec.Artist)
     .Include(rec => rec.Album)
     .Include(rec => rec.Genre)
     .Include(rec => rec.Language)
     .Include(rec => rec.Groups)
     .Where(rec => string.IsNullOrEmpty(filter)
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

    if (filterByDate)
    {
      query = query.Where(rec => tagFilter.StartDate!.Value.ToUniversalTime().Date <= rec.Date.ToUniversalTime().Date && rec.Date.ToUniversalTime().Date <= tagFilter.EndDate!.Value.ToUniversalTime().Date);
    }

    return query;
  }

  // a single language is part of combinations like de/ru, a combination only matches itself
  private static List<Guid> WithCombinations(ApplicationDBContext context, IList<Guid> languages)
  {
    var rows = context.Languages.Select(lang => new { lang.LanguageId, lang.Name }).ToList();
    var names = rows.Where(lang => languages.Contains(lang.LanguageId)).Select(lang => lang.Name).ToHashSet();
    return [.. languages.Union(rows.Where(lang => lang.Name.SplitLanguages().Any(names.Contains)).Select(lang => lang.LanguageId))];
  }

  private static List<Guid> LanguagesByName(ApplicationDBContext context) =>
    [.. context.Languages.Select(lang => new { lang.LanguageId, lang.Name })
      .AsEnumerable()
      .OrderBy(lang => lang.Name.ToLanguageNames(), StringComparer.InvariantCultureIgnoreCase)
      .ThenBy(lang => lang.LanguageId)
      .Select(lang => lang.LanguageId)];

  // patterns matching names, which contain one of the values; computed before the query, since the database cannot format strings
  private static string[] Contains(IEnumerable<string> values) => [.. values.Select(value => $"%{value}%")];

  public Record? Next(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, bool shuffle)
  {
    using var context = contextFactory();
    var query = Filter(context, filter, tagFilter, filterByGroups, [.. clientGroups]);
    return WithTranscriptState(context, DetermineRecord(query, id, repeat, shuffle));
  }

  public Record? Previous(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat)
  {
    using var context = contextFactory();
    var query = Filter(context, filter, tagFilter, filterByGroups, [.. clientGroups]);
    return WithTranscriptState(context, DetermineRecord(query, id, repeat, reverse: true));
  }

  public IList<Record> Upcoming(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, int count)
  {
    using var context = contextFactory();
    var query = Filter(context, filter, tagFilter, filterByGroups, [.. clientGroups]);
    // follows the same links as Next, so the preview matches what is played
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

    var records = query.Where(r => ids.Contains(r.RecordId)).AsEnumerable()
      .Select(r => MapModel(r)!)
      .OrderBy(r => ids.IndexOf(r.RecordId))
      .ToList();
    SetTranscriptStates(context, records);
    return records;
  }

  private static Record? WithTranscriptState(ApplicationDBContext context, Record? record)
  {
    if (record != null)
    {
      SetTranscriptStates(context, [record]);
    }

    return record;
  }

  private static Record? DetermineRecord(IQueryable<DBContext.Models.SeedRecord> query, Guid actualId, bool repeat, bool shuffle = false, bool reverse = false)
  {
    // If no element in result return null.
    var count = query.Count();
    if (count == 0)
    {
      return null;
    }

    // If shuffle, then the result is randomized take one random value from list
    if (shuffle)
    {
      var randomIndex = Random.Shared.Next(count);
      return MapModel(query.Skip(randomIndex).FirstOrDefault());
    }

    // If actual record is not in result, then filter has changed, start from beginning.
    if (query.FirstOrDefault(rec => rec.RecordId == actualId) == null)
    {
      return MapModel(query.FirstOrDefault(rec => rec.PreviousId == null));
    }

    // Skip all elements until id reached. Take the expected value. If previous is expected the query will be reversed.
    // If only the actualId is in result, the end or beginning has been reached.
    // Return null if no repeat is set, else return the first element if we want to get the next value, else get the last element.
    var actual = query.FirstOrDefault(rec => rec.RecordId == actualId);
    if (actual == null)
    {
      return null;
    }

    if (!reverse)
    {
      var nextId = actual.NextId;
      if (!nextId.HasValue && repeat)
      {
        return MapModel(query.FirstOrDefault(rec => rec.PreviousId == null));
      }

      return MapModel(query.FirstOrDefault(rec => rec.RecordId == nextId));
    }

    // return previous value
    var previousId = actual.PreviousId;
    if (!previousId.HasValue && repeat)
    {
      return MapModel(query.FirstOrDefault(rec => rec.NextId == null));
    }

    return MapModel(query.FirstOrDefault(rec => rec.RecordId == previousId));
  }

  private static IQueryable<DBContext.Models.SeedRecord> Filter(ApplicationDBContext context, string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups)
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

    var languageOrder = tagFilter.Sort == RecordSort.Language ? LanguagesByName(context).ToArray() : null;
    var languages = tagFilter.Languages.Count > 0 ? WithCombinations(context, tagFilter.Languages) : [];
    var paramCount = languageOrder == null ? 0 : 1;

    var filterGroupsQuery = filterByGroups ? $"WHERE rec.record_id IN (SELECT g1.records_record_id FROM public.groups_records AS g1 WHERE g1.groups_group_id = ANY({{{paramCount++}}}))" : "WHERE TRUE";
    var ilikeFilter = string.IsNullOrEmpty(filter) ? "%%" : $"%{filter}%";
    var filterQuery = string.IsNullOrEmpty(filter)
      ? $"AND rec.title ILIKE {{{paramCount++}}}"
      : $"AND (rec.title ILIKE {{{paramCount++}}} OR EXISTS (SELECT 1 FROM public.record_transcripts AS t WHERE t.record_id = rec.record_id AND t.search_vector @@ websearch_to_tsquery('simple', {{{paramCount++}}})) OR rec.record_id = ANY({{{paramCount++}}}))";


    var filterDateQuery = tagFilter.StartDate.HasValue && tagFilter.EndDate.HasValue && tagFilter.EndDate >= tagFilter.StartDate ? $"AND (('{tagFilter.StartDate.Value.ToUniversalTime().Date:O}' <= date_trunc('day', rec.date::timestamptz, 'UTC')) AND date_trunc('day', rec.date::timestamptz, 'UTC') <= '{tagFilter.EndDate.Value.ToUniversalTime().Date:O}')" : string.Empty;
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

  private static Record? MapModel(DBContext.Models.SeedRecord? record)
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

  public void SaveMetaData(RecordMetaData metaData, List<Guid> groups)
  {
    using var context = contextFactory();

    var record = context.Records.FirstOrDefault(record => record.Checksum == metaData.Checksum);
    if (record != null)
    {
      return;
    }

    record = new DBContext.Models.Record
    {
      Checksum = metaData.Checksum,
      FilePath = metaData.PhysicalFilePath,
      Date = metaData.Date,
      Duration = metaData.Duration,
      MimeType = metaData.MimeType,
      TrackNumber = metaData.TrackNumber,
      Title = string.IsNullOrWhiteSpace(metaData.Title) ? metaData.OriginalFileName : metaData.Title,
      TitleFromFileName = string.IsNullOrWhiteSpace(metaData.Title) && (metaData.OwnerInstance ?? Env.INSTANCE) == Env.INSTANCE,
      Bitrate = metaData.Bitrate,
      Cover = metaData.Cover,
      OwnerInstance = metaData.OwnerInstance ?? Env.INSTANCE,
    };

    // add groups
    var availableGroups = context.Groups.Where(g => groups.Contains(g.GroupId));
    foreach (var group in availableGroups)
    {
      record.Groups.Add(group);
    }

    record.ArtistId = metaData.ArtistId;
    record.GenreId = metaData.GenreId;
    record.AlbumId = metaData.AlbumId;
    record.LanguageId = metaData.LanguageId;

    if (metaData.Backup != null)
    {
      record.Backup = new DBContext.Models.RecordBackup
      {
        Session = metaData.Backup.Session,
        SessionName = metaData.Backup.SessionName,
        FileName = metaData.OriginalFileName,
        CreatedAt = DateTime.UtcNow,
      };
    }

    context.Records.Add(record);
    context.SaveChanges();
  }

  public async Task RemoveRecord(Guid recordId)
  {
    using var context = contextFactory();
    var record = context.Records.FirstOrDefault(rec => rec.RecordId == recordId);
    if (record == null)
    {
      return;
    }

    context.Records.Remove(record);
    await context.SaveChangesAsync().ConfigureAwait(false);

    // delete file from folder
    var filePath = $"{record.FilePath}{record.Checksum}";
    if (File.Exists(filePath))
    {
      File.Delete(filePath);
    }
  }

  public bool Exists(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records.FirstOrDefault(rec => rec.RecordId == id);
    if (record == null)
    {
      return false;
    }
    return File.Exists(Path.Combine(record.FilePath, record.Checksum));
  }

  public Record GetRecord(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records
      .Include(rec => rec.Album)
      .Include(rec => rec.Genre)
      .Include(rec => rec.Artist)
      .Include(rec => rec.Groups)
      .Include(rec => rec.Language)
      .First(rec => rec.RecordId == id);

    var model = MapModel(record);
    SetTranscriptStates(context, [model]);
    return model;
  }

  public Record? TryGetRecord(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records
      .Include(rec => rec.Album)
      .Include(rec => rec.Genre)
      .Include(rec => rec.Artist)
      .Include(rec => rec.Groups)
      .Include(rec => rec.Language)
      .FirstOrDefault(rec => rec.RecordId == id);
    if (record == null)
    {
      return null;
    }

    var model = MapModel(record);
    SetTranscriptStates(context, [model]);
    return model;
  }

  public IList<Record> GetRecordsByIds(IEnumerable<Guid> ids)
  {
    using var context = contextFactory();
    var recordIds = ids.Distinct().ToList();
    List<Record> records = [.. context.Records
      .Include(rec => rec.Album)
      .Include(rec => rec.Genre)
      .Include(rec => rec.Artist)
      .Include(rec => rec.Groups)
      .Include(rec => rec.Language)
      .AsSplitQuery()
      .Where(rec => recordIds.Contains(rec.RecordId))
      .AsEnumerable()
      .Select(MapModel)];
    SetTranscriptStates(context, records);
    return records;
  }

  public IList<(Guid Id, string Title)> Titles(bool filterByGroups, IList<Guid> groups)
  {
    using var context = contextFactory();
    return [.. context.Records
      .Where(rec => !filterByGroups || rec.Groups.Any(g => groups.Contains(g.GroupId)))
      .Select(rec => new { rec.RecordId, rec.Title })
      .AsEnumerable()
      .Select(rec => (rec.RecordId, rec.Title))];
  }

  public bool ReplaceFileNameTitle(Guid id, string title)
  {
    using var context = contextFactory();
    return context.Records
      .Where(rec => rec.RecordId == id && rec.TitleFromFileName && rec.OwnerInstance == Env.INSTANCE)
      .ExecuteUpdate(setter => setter.SetProperty(rec => rec.Title, title).SetProperty(rec => rec.TitleFromFileName, false)) > 0;
  }

  private static Record MapModel(DBContext.Models.Record record)
  {
    return new Record(
      record.RecordId,
      record.Title,
      record.TrackNumber,
      record.Artist?.Name,
      record.Date,
      record.Duration,
      record.Bitrate ?? 0,
      [.. record.Groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault))],
      record.Album?.AlbumName ?? string.Empty,
      record.Genre?.Name ?? string.Empty,
      (record.Language?.Name).ToLanguageNames(),
      record.Checksum,
      record.Cover ?? string.Empty,
      record.Locked,
      record.OwnerInstance)
    { AlbumId = record.AlbumId, ArtistId = record.ArtistId, GenreId = record.GenreId, LanguageId = record.LanguageId };
  }

  public async Task Update(Record record, (Guid? artistId, Guid? albumId, Guid? genreId, Guid? languageId) references, bool fromOwner = false)
  {
    using var context = contextFactory();

    var recordToUpdated = context.Records
      .Include(rec => rec.Artist)
      .Include(rec => rec.Album)
      .Include(rec => rec.Genre)
      .Include(rec => rec.Groups)
      .Include(rec => rec.Language)
      .FirstOrDefault(rec => rec.RecordId == record.RecordId);
    if (recordToUpdated == null)
    {
      return;
    }

    // Update title
    if (recordToUpdated.OwnerInstance == Env.INSTANCE || fromOwner)
    {
      recordToUpdated.TitleFromFileName &= recordToUpdated.Title == record.Title;
      recordToUpdated.Title = record.Title;
      recordToUpdated.Date = fromOwner ? record.Date : recordToUpdated.Date.MoveTrack(recordToUpdated.TrackNumber, record.TrackNumber);
      recordToUpdated.TrackNumber = record.TrackNumber;
      recordToUpdated.ArtistId = references.artistId;
      recordToUpdated.AlbumId = references.albumId;
      recordToUpdated.GenreId = references.genreId;
      recordToUpdated.LanguageId = references.languageId;
      recordToUpdated.Cover = record.Cover;
    }

    recordToUpdated.Locked = record.Locked;

    // update groups
    var addedGroups = record.Groups
       .Where(g => groupRepository.GroupExists(g.Id).GetAwaiter().GetResult())
       .Where(g => !recordToUpdated.Groups.Any(rg => rg.GroupId == g.Id))
       .Select(g => new DBContext.Models.Group
       {
         GroupId = g.Id,
         Name = g.Name,
         IsDefault = g.IsDefault
       })
       .ToArray();

    var deletedGroups = recordToUpdated.Groups
      .Where(g => !record.Groups.Any(rg => rg.Id == g.GroupId))
      .ToArray();

    foreach (var addedGroup in addedGroups)
    {
      recordToUpdated.Groups.Add(addedGroup);
    }

    foreach (var deletedGroup in deletedGroups)
    {
      recordToUpdated.Groups.Remove(deletedGroup);
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public byte[]? Peaks(Guid id)
  {
    using var context = contextFactory();
    return context.RecordPeaks.Where(p => p.RecordId == id).Select(p => p.Peaks).FirstOrDefault();
  }

  public void SavePeaks(Guid id, byte[] peaks)
  {
    using var context = contextFactory();
    var stored = context.RecordPeaks.Find(id);
    if (stored == null)
    {
      context.RecordPeaks.Add(new DBContext.Models.RecordPeaks { RecordId = id, Peaks = peaks });
    }
    else
    {
      stored.Peaks = peaks;
    }

    context.SaveChanges();
  }

  public IList<Guid> WithoutPeaks()
  {
    using var context = contextFactory();
    return [.. context.Records
      .Where(rec => !context.RecordPeaks.Any(p => p.RecordId == rec.RecordId))
      .OrderByDescending(rec => rec.Date)
      .Select(rec => rec.RecordId)];
  }

  public (string Path, TimeSpan Duration) AudioFile(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records.Where(rec => rec.RecordId == id).Select(rec => new { rec.FilePath, rec.Checksum, rec.Duration }).First();
    return (Path.Combine(record.FilePath, record.Checksum), record.Duration);
  }

  public RecordStream StreamRecord(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records.First(rec => rec.RecordId == id);
    var stream = File.OpenRead(Path.Combine(record.FilePath, record.Checksum));
    return new RecordStream(record.MimeType, stream) { FileName = record.Title };
  }

  public bool IsInGroup(Guid id, IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();
    var groups = clientGroups.ToList();
    return context.Records.Any(rec => rec.RecordId == id && rec.Groups.Any(g => groups.Contains(g.GroupId)));
  }

  public async Task<IList<Guid>> InGroups(IEnumerable<Guid> ids, IList<Guid> clientGroups)
  {
    using var context = contextFactory();
    var recordIds = ids.Distinct().ToList();
    return await context.Records
      .Where(rec => recordIds.Contains(rec.RecordId) && rec.Groups.Any(g => clientGroups.Contains(g.GroupId)))
      .Select(rec => rec.RecordId)
      .ToListAsync()
      .ConfigureAwait(false);
  }

  public IList<Guid> GetExistingIds(IEnumerable<Guid> ids)
  {
    using var context = contextFactory();
    var recordIds = ids.Distinct().ToList();
    return [.. context.Records.Where(rec => recordIds.Contains(rec.RecordId)).Select(rec => rec.RecordId)];
  }

  public string GetFilePath(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records.First(rec => rec.RecordId == id);
    return Path.Combine(record.FilePath, record.Checksum);
  }

  public List<Record> GetRecords(List<string> checksums, IList<Guid> clientGroups)
  {
    using var context = contextFactory();
    List<Record> records = [.. context.Records
      .Include(rec => rec.Artist)
      .Include(rec => rec.Album)
      .Include(rec => rec.Genre)
      .Include(rec => rec.Groups)
      .Include(rec => rec.Language)
      .Where(rec => checksums.Contains(rec.Checksum))
      .Where(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId)))
      .Select(rec => MapModel(rec))];
    SetTranscriptStates(context, records);
    return records;
  }

  public void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var rAssign = context.Records
      .Include(app => app.Groups)
      .Where(rec => items.Contains(rec.RecordId)).ToList();
    var gAssign = context.Groups
     .Where(g => groups.Contains(g.GroupId));
    foreach (var record in rAssign)
    {
      record.Groups = record.Groups = [.. record.Groups.Where(rg => initGroups.Contains(rg.GroupId) && !groups.Contains(rg.GroupId)).Union(gAssign)];
    }
    context.SaveChanges();
    scope.Complete();
  }

  public void AssignFolder(IEnumerable<RecordFolder> items, List<Guid> initGroups, List<Guid> groups)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var gAssign = context.Groups.Where(g => groups.Contains(g.GroupId));
    foreach (var folder in items)
    {
      var dateRange = folder.ToDateRange();
      var records = context.Records.Include(app => app.Groups).Where(rec => rec.Date.Date >= dateRange.Item1 && rec.Date.Date <= dateRange.Item2).ToList();

      foreach (var record in records)
      {
        record.Groups = record.Groups = [.. record.Groups.Where(rg => initGroups.Contains(rg.GroupId) && !groups.Contains(rg.GroupId)).Union(gAssign)];
      }
    }
    context.SaveChanges();
    scope.Complete();
  }

  public void Lock(List<Guid> items)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var rAssign = context.Records
      .Where(rec => items.Contains(rec.RecordId)).ToList();
    foreach (var record in rAssign)
    {
      record.Locked = !record.Locked;
    }
    context.SaveChanges();
    scope.Complete();
  }

  public void LockFolder(IEnumerable<RecordFolder> items)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    foreach (var folder in items)
    {
      var dateRange = folder.ToDateRange();
      var records = context.Records.Where(rec => rec.Date.Date >= dateRange.Item1 && rec.Date.Date <= dateRange.Item2).ToList();

      foreach (var record in records)
      {
        record.Locked = !record.Locked;
      }
    }
    context.SaveChanges();
    scope.Complete();
  }

  public Groups GetAssignedGroups(List<Guid> items)
  {
    using var context = contextFactory();
    var groups = context.Groups
      .Where(g => g.Records.Any(c => items.Contains(c.RecordId)));

    var count = groups.Count();

    return new Groups
    {
      TotalCount = count,
      Items = [.. groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault))],
    };
  }

  public Groups GetAssignedFolderGroups(IEnumerable<RecordFolder> folders)
  {
    using var context = contextFactory();
    var recs = new List<Guid>();
    foreach (var folder in folders)
    {
      var dateRange = folder.ToDateRange();
      recs.AddRange(context.Records.Where(rec => rec.Date.Date >= dateRange.Item1 && rec.Date.Date <= dateRange.Item2).Select(r => r.RecordId));
    }

    var groups = context.Groups
      .Where(g => g.Records.Any(c => recs.Contains(c.RecordId)));

    var count = groups.Count();

    return new Groups
    {
      TotalCount = count,
      Items = [.. groups.Select(g => new Group(g.GroupId, g.Name, g.IsDefault))],
    };
  }

  public List<Guid> GetRecords(RecordFolder folder)
  {
    using var context = contextFactory();
    var dateRange = folder.ToDateRange();
    return [.. context.Records.Where(rec => rec.Date.Date >= dateRange.Item1 && rec.Date.Date <= dateRange.Item2).Select(rec => rec.RecordId)];
  }


  public IList<Guid> GetRecordIdsByOwner(string ownerInstance)
  {
    using var context = contextFactory();
    return [.. context.Records.Where(rec => rec.OwnerInstance == ownerInstance).Select(rec => rec.RecordId)];
  }

  public Guid? GetRecordIdByChecksum(string checksum)
  {
    using var context = contextFactory();
    return context.Records.Where(rec => rec.Checksum == checksum).Select(rec => (Guid?)rec.RecordId).FirstOrDefault();
  }

  public IList<string> GetOwnerInstances()
  {
    using var context = contextFactory();
    return [.. context.Records.Select(rec => rec.OwnerInstance).Distinct().OrderBy(i => i)];
  }
}
