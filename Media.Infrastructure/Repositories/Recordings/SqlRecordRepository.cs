using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Recordings;
using Media.DBContext;
using Media.Infrastructure.Repositories.ClientAccess;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Media.Infrastructure.Repositories.Recordings;

public class SqlRecordsRepository(Func<ApplicationDBContext> contextFactory) : IRecordRepository
{
  public bool IsIndexed(string checksum)
  {
    using var context = contextFactory();
    return context.Records.Any(record => record.Checksum == checksum);
  }

  public Records List(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip = Application.Constants.List.Skip, int take = Application.Constants.List.Take)
  {
    using var context = contextFactory();
    var query = RecordFilterQuery.Create(context, filter, tagFilter, filterByGroups, groups);

    var languageOrder = tagFilter.Sort == RecordSort.Language ? RecordFilterQuery.LanguagesByName(context) : [];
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

    var (count, records) = query.Page(skip, take, rec => RecordMapping.ToModel(rec));
    context.LoadSyncStates(records);
    context.LoadTranscriptStates(records);
    return new Records { TotalCount = count, Items = records };
  }

  public RecordFolders ListFolder(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip, int take)
  {
    using var context = contextFactory();
    var dateFilterSet = tagFilter.HasPeriod;
    var query = RecordFilterQuery.Create(context, filter, tagFilter, filterByGroups, groups);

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

  public Record? Next(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, bool shuffle)
  {
    using var context = contextFactory();
    var query = RecordPlayOrder.Create(context, filter, tagFilter, filterByGroups, [.. clientGroups]);
    return WithTranscriptState(context, shuffle ? query.Random() : query.After(id, repeat));
  }

  public Record? Previous(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat)
  {
    using var context = contextFactory();
    var query = RecordPlayOrder.Create(context, filter, tagFilter, filterByGroups, [.. clientGroups]);
    return WithTranscriptState(context, query.Before(id, repeat));
  }

  public IList<Record> Upcoming(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, int count)
  {
    using var context = contextFactory();
    var records = RecordPlayOrder.Create(context, filter, tagFilter, filterByGroups, [.. clientGroups]).Following(id, repeat, count);
    context.LoadTranscriptStates(records);
    return records;
  }

  private static Record? WithTranscriptState(ApplicationDBContext context, Record? record)
  {
    if (record != null)
    {
      context.LoadTranscriptStates([record]);
    }

    return record;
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

  public Record GetRecord(Guid id) => TryGetRecord(id) ?? throw new InvalidOperationException($"The record '{id}' does not exist.");

  public Record? TryGetRecord(Guid id)
  {
    using var context = contextFactory();
    var record = context.Records.WithTags().FirstOrDefault(rec => rec.RecordId == id);
    return WithTranscriptState(context, record == null ? null : RecordMapping.ToModel(record));
  }

  public IList<Record> GetRecordsByIds(IEnumerable<Guid> ids)
  {
    using var context = contextFactory();
    var recordIds = ids.Distinct().ToList();
    List<Record> records = [.. context.Records
      .WithTags()
      .AsSplitQuery()
      .Where(rec => recordIds.Contains(rec.RecordId))
      .AsEnumerable()
      .Select(RecordMapping.ToModel)];
    context.LoadTranscriptStates(records);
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

  public async Task Update(Record record, (Guid? artistId, Guid? albumId, Guid? genreId, Guid? languageId) references, bool fromOwner = false)
  {
    using var context = contextFactory();

    var recordToUpdated = context.Records
      .WithTags()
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
    recordToUpdated.Groups.Replace(context, record.Groups.Select(g => g.Id));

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
      .WithTags()
      .Where(rec => checksums.Contains(rec.Checksum))
      .Where(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId)))
      .Select(rec => RecordMapping.ToModel(rec))];
    context.LoadTranscriptStates(records);
    return records;
  }

  public void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups) =>
    ChangeGroups(records => [records.Where(rec => items.Contains(rec.RecordId))], initGroups, groups);

  public void AssignFolder(IEnumerable<RecordFolder> items, List<Guid> initGroups, List<Guid> groups) =>
    ChangeGroups(records => items.Select(records.In), initGroups, groups);

  private void ChangeGroups(Func<IQueryable<DBContext.Models.Record>, IEnumerable<IQueryable<DBContext.Models.Record>>> select, List<Guid> initGroups, List<Guid> groups)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    var assigned = context.Groups.Where(g => groups.Contains(g.GroupId)).ToList();
    foreach (var record in select(context.Records.Include(rec => rec.Groups)).SelectMany(records => records.ToList()))
    {
      record.Groups = record.Groups.Merge(initGroups, assigned);
    }

    context.SaveChanges();
    scope.Complete();
  }

  public void Lock(List<Guid> items) => ToggleLock(records => [records.Where(rec => items.Contains(rec.RecordId))]);

  public void LockFolder(IEnumerable<RecordFolder> items) => ToggleLock(records => items.Select(records.In));

  private void ToggleLock(Func<IQueryable<DBContext.Models.Record>, IEnumerable<IQueryable<DBContext.Models.Record>>> select)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = contextFactory();
    foreach (var record in select(context.Records).SelectMany(records => records.ToList()))
    {
      record.Locked = !record.Locked;
    }

    context.SaveChanges();
    scope.Complete();
  }

  public Groups GetAssignedGroups(List<Guid> items)
  {
    using var context = contextFactory();
    return context.Groups.Where(g => g.Records.Any(c => items.Contains(c.RecordId))).ToModel();
  }

  public Groups GetAssignedFolderGroups(IEnumerable<RecordFolder> folders) => GetAssignedGroups([.. folders.SelectMany(GetRecords)]);

  public List<Guid> GetRecords(RecordFolder folder)
  {
    using var context = contextFactory();
    return [.. context.Records.In(folder).Select(rec => rec.RecordId)];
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
