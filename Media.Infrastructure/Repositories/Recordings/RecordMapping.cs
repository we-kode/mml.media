using Media.Application.Constants;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Recordings;
using Media.Application.Types.Federation;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Infrastructure.Repositories.Recordings;

/// <summary>
/// Loads stored records with everything belonging to them.
/// </summary>
internal static class RecordMapping
{
  /// <summary>
  /// Includes the artist, album, genre, language and groups of the records.
  /// </summary>
  /// <param name="query">The records.</param>
  internal static IQueryable<DBContext.Models.Record> WithTags(this IQueryable<DBContext.Models.Record> query) => query
    .Include(rec => rec.Artist)
    .Include(rec => rec.Album)
    .Include(rec => rec.Genre)
    .Include(rec => rec.Language)
    .Include(rec => rec.Groups);

  /// <summary>
  /// Returns the records of a folder.
  /// </summary>
  /// <param name="query">The records.</param>
  /// <param name="folder">The folder.</param>
  internal static IQueryable<DBContext.Models.Record> In(this IQueryable<DBContext.Models.Record> query, RecordFolder folder)
  {
    var (start, end) = folder.ToDateRange();
    return query.Where(rec => rec.Date.Date >= start && rec.Date.Date <= end);
  }

  /// <summary>
  /// Creates the model of a record loaded with <see cref="WithTags"/>.
  /// </summary>
  /// <param name="record">The stored record.</param>
  internal static Record ToModel(DBContext.Models.Record record)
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

  /// <summary>
  /// Sets which records have a transcript.
  /// </summary>
  /// <param name="context">The database.</param>
  /// <param name="records">The loaded records.</param>
  internal static void LoadTranscriptStates(this ApplicationDBContext context, IList<Record> records)
  {
    var ids = records.Select(r => r.RecordId).ToList();
    var transcribed = context.RecordTranscripts.Where(t => ids.Contains(t.RecordId)).Select(t => t.RecordId).ToHashSet();
    foreach (var record in records)
    {
      record.HasTranscript = transcribed.Contains(record.RecordId);
    }
  }

  /// <summary>
  /// Sets the state of the synchronization of the records with partners.
  /// </summary>
  /// <param name="context">The database.</param>
  /// <param name="records">The loaded records.</param>
  internal static void LoadSyncStates(this ApplicationDBContext context, IList<Record> records)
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
}
