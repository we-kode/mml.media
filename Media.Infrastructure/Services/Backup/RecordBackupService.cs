using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Types.Backup;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Backup;

public class RecordBackupService(IBackupRepository backupRepository, IBackupTarget target, IBackupService backupService, IRecordRepository recordRepository) : IRecordBackupService
{
  public async Task<BackupDetails?> Get(Guid recordId)
  {
    if (recordRepository.TryGetRecord(recordId) is not { } record)
    {
      return null;
    }

    var link = await backupRepository.Get(recordId).ConfigureAwait(false);
    var path = backupService.Settings().Rule.CreatePath(record.ToBackupValues(link?.Session, link?.SessionName, link?.FileName));
    return new BackupDetails(link, path, link?.Path == null || link.Path.IsVariantOf(path));
  }

  public Task Create(IReadOnlyCollection<Guid> recordIds) => backupRepository.Add(recordIds);

  public async Task<BackupLinkResult> Create(Guid recordId, string path)
  {
    if (!path.IsBackupPath())
    {
      return BackupLinkResult.InvalidPath;
    }

    if (recordRepository.TryGetRecord(recordId) == null)
    {
      return BackupLinkResult.NotFound;
    }

    if (await backupRepository.Get(recordId).ConfigureAwait(false) != null
      || await backupRepository.IsUsed(recordId, path).ConfigureAwait(false)
      || await target.Exists(Drive(), path).ConfigureAwait(false))
    {
      return BackupLinkResult.Conflict;
    }

    await backupRepository.Add([recordId]).ConfigureAwait(false);
    await backupRepository.Reserve(recordId, path).ConfigureAwait(false);
    return BackupLinkResult.Saved;
  }

  public async Task<BackupLinkResult> Link(Guid recordId, string path)
  {
    if (!path.IsBackupPath())
    {
      return BackupLinkResult.InvalidPath;
    }

    if (recordRepository.TryGetRecord(recordId) == null || !await target.Exists(Drive(), path).ConfigureAwait(false))
    {
      return BackupLinkResult.NotFound;
    }

    if (await backupRepository.IsUsed(recordId, path).ConfigureAwait(false))
    {
      return BackupLinkResult.Conflict;
    }

    await backupRepository.Link(recordId, path).ConfigureAwait(false);
    return BackupLinkResult.Saved;
  }

  public Task Unlink(Guid recordId) => backupRepository.Remove(recordId);

  public async Task<BackupLinkResult> Retry(Guid recordId)
  {
    if (await backupRepository.Get(recordId).ConfigureAwait(false) is not { } link)
    {
      return BackupLinkResult.NotFound;
    }

    await backupRepository.Restart(recordId, link.FileState).ConfigureAwait(false);
    return BackupLinkResult.Saved;
  }

  public async Task<BackupLinkResult> Rename(Guid recordId) =>
    await backupRepository.RequestRename(recordId).ConfigureAwait(false) ? BackupLinkResult.Saved : BackupLinkResult.NotFound;

  public async Task<IList<BackupEntry>?> Browse(string path)
  {
    if (path.Length > 0 && !path.IsRelativePath())
    {
      return null;
    }

    if (await target.List(Drive(), path).ConfigureAwait(false) is not { } entries)
    {
      return null;
    }

    var prefix = path.Length > 0 ? $"{path}/" : string.Empty;
    var linked = await backupRepository.Used(entries.Where(e => !e.IsFolder).Select(e => prefix + e.Name)).ConfigureAwait(false);
    return [.. entries.Select(e => e with { IsLinked = !e.IsFolder && linked.Contains((prefix + e.Name).ToLowerInvariant()) })];
  }

  private string Drive() => backupService.ConnectedDrive ?? throw new IOException("No backup folder is connected.");
}
