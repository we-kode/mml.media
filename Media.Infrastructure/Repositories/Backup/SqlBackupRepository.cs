using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.DBContext;
using Media.DBContext.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Media.Infrastructure.Repositories.Backup;

public class SqlBackupRepository(Func<ApplicationDBContext> contextFactory) : IBackupRepository
{
  /// <summary>
  /// Number of failed attempts, from which the backup of a record needs attention.
  /// </summary>
  public const int ProblemAttempts = 5;

  private const string Separator = "\u001f";

  /// <summary>
  /// Returns the ids of the linked records, whose backup has one of the states.
  /// </summary>
  /// <param name="context">The database context.</param>
  /// <param name="states">The states.</param>
  public static IQueryable<Guid> InState(ApplicationDBContext context, IEnumerable<RecordBackupState> states) =>
    Links(context).Where(l => states.Contains(l.State)).Select(l => l.Link.RecordId);

  public async Task<IList<BackupJob>> Due(DateTime now, int take)
  {
    using var context = contextFactory();
    return await Links(context)
      .Where(l => l.Link.State == (int)BackupFileState.Linked && l.Link.NextAttemptAt <= now && l.IsOutdated)
      .OrderBy(l => l.Link.Fingerprint != null).ThenBy(l => l.Link.CreatedAt).ThenBy(l => l.Link.RecordId)
      .Take(take)
      .Select(l => new BackupJob
      {
        RecordId = l.Link.RecordId,
        Fingerprint = l.CurrentFingerprint,
        WrittenFingerprint = l.Link.Fingerprint,
        Path = l.Link.Path,
        Session = l.Link.Session,
        SessionName = l.Link.SessionName,
        FileName = l.Link.FileName,
        Written = l.Link.Size != null && l.Link.ModifiedAt != null ? new BackupFile(l.Link.Size.Value, l.Link.ModifiedAt.Value) : null,
        Rename = l.Link.Rename,
        Attempts = l.Link.Attempts,
        CreatedAt = l.Link.CreatedAt,
        TitleFromFileName = l.Link.Record.TitleFromFileName,
      })
      .ToListAsync().ConfigureAwait(false);
  }

  public async Task<bool> Reserve(Guid recordId, string path)
  {
    if (await IsUsed(recordId, path).ConfigureAwait(false))
    {
      return false;
    }

    await Update(b => b.RecordId == recordId, s => s.SetProperty(b => b.Path, path)).ConfigureAwait(false);
    return true;
  }

  public async Task<bool> IsUsed(Guid recordId, string path)
  {
    using var context = contextFactory();
    var lowerPath = path.ToLowerInvariant();
#pragma warning disable CA1862 // translated to SQL
    return await context.RecordBackups.AnyAsync(b => b.RecordId != recordId && b.Path!.ToLower() == lowerPath).ConfigureAwait(false);
#pragma warning restore CA1862
  }

  public async Task<ISet<string>> Used(IEnumerable<string> paths)
  {
    using var context = contextFactory();
    var lowerPaths = paths.Select(path => path.ToLowerInvariant()).ToList();
    return (await context.RecordBackups.Where(b => b.Path != null && lowerPaths.Contains(b.Path.ToLower())).Select(b => b.Path!).ToListAsync().ConfigureAwait(false))
      .Select(path => path.ToLowerInvariant())
      .ToHashSet();
  }

  public async Task<BackupLink?> Get(Guid recordId)
  {
    using var context = contextFactory();
    return await Links(context)
      .Where(l => l.Link.RecordId == recordId)
      .Select(l => new BackupLink
      {
        Path = l.Link.Path,
        State = l.State,
        FileState = (BackupFileState)l.Link.State,
        Error = l.Link.LastError,
        WrittenAt = l.Link.WrittenAt,
        NextAttemptAt = l.Link.NextAttemptAt,
        Session = l.Link.Session,
        SessionName = l.Link.SessionName,
        FileName = l.Link.FileName,
      })
      .FirstOrDefaultAsync().ConfigureAwait(false);
  }

  public async Task Add(IReadOnlyCollection<Guid> recordIds)
  {
    using var context = contextFactory();
    var now = DateTime.UtcNow;
    var ids = await context.Records.Where(r => recordIds.Contains(r.RecordId) && r.Backup == null).Select(r => r.RecordId).ToListAsync().ConfigureAwait(false);
    context.RecordBackups.AddRange(ids.Select(id => new RecordBackup { RecordId = id, CreatedAt = now }));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task Link(Guid recordId, string path)
  {
    await Add([recordId]).ConfigureAwait(false);
    await Update(b => b.RecordId == recordId, s =>
    {
      s.SetProperty(b => b.Path, path).SetProperty(b => b.WrittenAt, (DateTime?)null);
      Restart(s, BackupFileState.Changed);
    }).ConfigureAwait(false);
  }

  public async Task Remove(Guid recordId)
  {
    using var context = contextFactory();
    await context.RecordBackups.Where(b => b.RecordId == recordId).ExecuteDeleteAsync().ConfigureAwait(false);
  }

  public Task Restart(Guid recordId, BackupFileState state) => Update(b => b.RecordId == recordId, s => Restart(s, state));

  public Task<bool> RequestRename(Guid recordId) =>
    Update(
      b => b.RecordId == recordId && b.Fingerprint != null && b.State == (int)BackupFileState.Linked,
      s => s.SetProperty(b => b.Rename, true).SetProperty(b => b.NextAttemptAt, DateTime.UtcNow));

  public Task Renamed(Guid recordId, string path) =>
    Update(b => b.RecordId == recordId, s => ResetAttempts(s).SetProperty(b => b.Path, path).SetProperty(b => b.Rename, false));

  public async Task<BackupCounts> Counts()
  {
    using var context = contextFactory();
    var counts = await Links(context).GroupBy(l => l.State).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count).ConfigureAwait(false);
    return new BackupCounts(
      counts.GetValueOrDefault(RecordBackupState.Waiting),
      counts.GetValueOrDefault(RecordBackupState.Problem),
      await context.RecordBackups.Where(b => b.Fingerprint == null).MinAsync(b => (DateTime?)b.CreatedAt).ConfigureAwait(false));
  }

  public Task Complete(Guid recordId, string path, string fingerprint, BackupFile file) =>
    Update(b => b.RecordId == recordId && b.Path == path, s => ResetAttempts(s)
      .SetProperty(b => b.Fingerprint, fingerprint)
      .SetProperty(b => b.Size, file.Size)
      .SetProperty(b => b.ModifiedAt, file.ModifiedAt)
      .SetProperty(b => b.WrittenAt, DateTime.UtcNow));

  public Task SetState(Guid recordId, BackupFileState state) =>
    Update(b => b.RecordId == recordId, s => s.SetProperty(b => b.State, (int)state).SetProperty(b => b.LastError, (string?)null));

  public Task Postpone(Guid recordId, DateTime nextAttemptAt, string? error = null) =>
    Update(b => b.RecordId == recordId, s =>
    {
      s.SetProperty(b => b.NextAttemptAt, nextAttemptAt).SetProperty(b => b.LastError, error);
      if (error != null)
      {
        s.SetProperty(b => b.Attempts, b => b.Attempts + 1);
      }
    });

  public async Task<int> NextSession(DateOnly date)
  {
    using var context = contextFactory();
    var start = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
    var end = date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
    return (await context.RecordBackups.Where(b => b.Record.Date >= start && b.Record.Date < end).MaxAsync(b => b.Session).ConfigureAwait(false) ?? 0) + 1;
  }

  private async Task<bool> Update(Expression<Func<RecordBackup, bool>> links, Action<UpdateSettersBuilder<RecordBackup>> setters)
  {
    using var context = contextFactory();
    return await context.RecordBackups.Where(links).ExecuteUpdateAsync(setters).ConfigureAwait(false) > 0;
  }

  private static UpdateSettersBuilder<RecordBackup> ResetAttempts(UpdateSettersBuilder<RecordBackup> setters) =>
    setters.SetProperty(b => b.Attempts, 0).SetProperty(b => b.LastError, (string?)null);

  private static void Restart(UpdateSettersBuilder<RecordBackup> setters, BackupFileState state)
  {
    ResetAttempts(setters).SetProperty(b => b.State, (int)BackupFileState.Linked).SetProperty(b => b.NextAttemptAt, DateTime.UtcNow);
    if (state != BackupFileState.Linked)
    {
      setters
        .SetProperty(b => b.Fingerprint, state == BackupFileState.Missing ? null : string.Empty)
        .SetProperty(b => b.Size, (long?)null)
        .SetProperty(b => b.ModifiedAt, (DateTime?)null)
        .SetProperty(b => b.Rename, false);
    }
  }

  private static IQueryable<LinkState> Links(ApplicationDBContext context) =>
    context.RecordBackups
      .Select(b => new
      {
        Link = b,
        // contains all metadata written to the files, so no change of a record, genre, artist, album or cover is missed
        CurrentFingerprint = ApplicationDBContext.Md5(string.Join(Separator, new string?[]
        {
          b.Record.Title, b.Record.TrackNumber.ToString(), (b.Record.Date - DateTime.UnixEpoch).TotalSeconds.ToString(),
          b.Record.Artist!.Name, b.Record.Album!.AlbumName, b.Record.Genre!.Name, b.Record.Language!.Name, b.Record.Cover,
        })),
      })
      .Select(b => new { b.Link, b.CurrentFingerprint, IsOutdated = b.Link.Rename || b.Link.Fingerprint != b.CurrentFingerprint })
      .Select(b => new LinkState
      {
        Link = b.Link,
        CurrentFingerprint = b.CurrentFingerprint,
        IsOutdated = b.IsOutdated,
        State = b.Link.State != (int)BackupFileState.Linked || b.Link.Attempts >= ProblemAttempts ? RecordBackupState.Problem
          : b.IsOutdated ? RecordBackupState.Waiting
          : RecordBackupState.Saved,
      });

  private sealed class LinkState
  {
    public required RecordBackup Link { get; init; }
    public required string CurrentFingerprint { get; init; }
    public required bool IsOutdated { get; init; }
    public required RecordBackupState State { get; init; }
  }
}
