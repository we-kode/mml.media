using Media.Application.Constants.Backup;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.Infrastructure.IO;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Backup;

public class BackupProcessor(
  IBackupRepository backupRepository,
  IBackupTarget target,
  IBackupService backupService,
  IRecordRepository recordRepository,
  IAiRepository aiRepository,
  ICoverLoader coverLoader,
  ILogger<BackupProcessor> logger) : IBackupProcessor
{
  private const int BatchSize = 20;
  private const int MaxDelayMinutes = 360;
  private static readonly TimeSpan TitleCheckInterval = TimeSpan.FromMinutes(1);
  private static readonly TimeSpan MaxTitleDelay = TimeSpan.FromDays(1);

  // file systems store dates with different precision
  private static readonly TimeSpan DateTolerance = TimeSpan.FromSeconds(2);

  public async Task ProcessDue(DateTime now, CancellationToken cancellationToken)
  {
    if (backupService.ConnectedDrive is not { } drive)
    {
      return;
    }

    IList<BackupJob> jobs;
    while ((jobs = await backupRepository.Due(now, BatchSize).ConfigureAwait(false)).Count > 0)
    {
      foreach (var job in jobs)
      {
        cancellationToken.ThrowIfCancellationRequested();
        if ((await target.Check(drive).ConfigureAwait(false)).State != BackupTargetState.Connected)
        {
          return;
        }

        if (await Execute(drive, job, now, cancellationToken).ConfigureAwait(false) is { } error)
        {
          var delay = Math.Min(Math.Pow(2, job.Attempts), MaxDelayMinutes);
          await backupRepository.Postpone(job.RecordId, now.AddMinutes(delay), error).ConfigureAwait(false);
          if (error == BackupErrors.DiskFull)
          {
            return;
          }
        }
      }
    }
  }

  private async Task<string?> Execute(string drive, BackupJob job, DateTime now, CancellationToken cancellationToken)
  {
    try
    {
      var rule = backupService.Settings().Rule;
      if (job.WrittenFingerprint == null && WaitsForTitle(job, rule, now))
      {
        await backupRepository.Postpone(job.RecordId, now + TitleCheckInterval).ConfigureAwait(false);
        return null;
      }

      if (recordRepository.TryGetRecord(job.RecordId) is not { } record)
      {
        return null;
      }

      var cover = string.IsNullOrEmpty(record.Cover) ? null : await coverLoader.Load(record.Cover).ConfigureAwait(false);
      if (job.WrittenFingerprint == null)
      {
        await Create(drive, job, record, cover, rule, cancellationToken).ConfigureAwait(false);
      }
      else if (job.Rename)
      {
        await Rename(drive, job, record, rule).ConfigureAwait(false);
      }
      else
      {
        await Update(drive, job, record, cover, cancellationToken).ConfigureAwait(false);
      }

      return null;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      throw;
    }
    catch (Exception e)
    {
      logger.LogWarning(e, "Record {RecordId} could not be backed up.", job.RecordId);
      return e switch
      {
        FileNotFoundException => BackupErrors.SourceMissing,
        UnauthorizedAccessException => BackupErrors.AccessDenied,
        IOException io => io.IsDiskFull() ? BackupErrors.DiskFull : BackupErrors.Unreachable,
        _ => BackupErrors.Failed,
      };
    }
  }

  // the name of a file is kept later, so it is only created with its final title
  private bool WaitsForTitle(BackupJob job, BackupRule rule, DateTime now) =>
    job.TitleFromFileName
    && now - job.CreatedAt < MaxTitleDelay
    && rule.Uses(BackupPartType.Title)
    && aiRepository.HasOpenJob(job.RecordId);

  private async Task Create(string drive, BackupJob job, Record record, byte[]? cover, BackupRule rule, CancellationToken cancellationToken)
  {
    using var audio = File.OpenRead(recordRepository.GetFilePath(record.RecordId));
    var path = rule.CreatePath(Values(job, record));
    foreach (var candidate in new[] { job.Path }.OfType<string>().Concat(path.Variants()).Distinct())
    {
      if (target.Find(drive, candidate) is { } existing)
      {
        // an interrupted attempt may have written the file already
        if (candidate == job.Path && await ReadInterrupted(drive, candidate, job, cancellationToken).ConfigureAwait(false) is { } fingerprint)
        {
          await backupRepository.Complete(job.RecordId, candidate, fingerprint, existing).ConfigureAwait(false);
          return;
        }

        continue;
      }

      if (!await backupRepository.Reserve(job.RecordId, candidate).ConfigureAwait(false))
      {
        continue;
      }

      using var content = new PrefixedStream(record.ToBackupTag(cover, Mark(job)), audio);
      var file = await target.Write(drive, candidate, content, false, cancellationToken).ConfigureAwait(false);
      await backupRepository.Complete(job.RecordId, candidate, job.Fingerprint, file).ConfigureAwait(false);
      return;
    }

    throw new InvalidOperationException("No free file name was found.");
  }

  // the tags are updated with the next attempt, if they changed as well
  private async Task Rename(string drive, BackupJob job, Record record, BackupRule rule)
  {
    if (target.Find(drive, job.Path!) == null)
    {
      await backupRepository.SetState(job.RecordId, BackupFileState.Missing).ConfigureAwait(false);
      return;
    }

    foreach (var candidate in rule.CreatePath(Values(job, record)).Variants())
    {
      if (candidate != job.Path)
      {
        if (target.Find(drive, candidate) != null || await backupRepository.IsUsed(job.RecordId, candidate).ConfigureAwait(false))
        {
          continue;
        }

        target.Move(drive, job.Path!, candidate);
      }

      await backupRepository.Renamed(job.RecordId, candidate).ConfigureAwait(false);
      return;
    }

    throw new InvalidOperationException("No free file name was found.");
  }

  private async Task Update(string drive, BackupJob job, Record record, byte[]? cover, CancellationToken cancellationToken)
  {
    if (target.Find(drive, job.Path!) is not { } existing)
    {
      await backupRepository.SetState(job.RecordId, BackupFileState.Missing).ConfigureAwait(false);
      return;
    }

    await WithCopy(drive, job.Path!, async copy =>
    {
      if (job.Written != null && !IsSame(existing, job.Written))
      {
        // an interrupted attempt may have written the file already
        if (InterruptedFingerprint(copy, job) is { } fingerprint)
        {
          await backupRepository.Complete(job.RecordId, job.Path!, fingerprint, existing).ConfigureAwait(false);
        }
        else
        {
          await backupRepository.SetState(job.RecordId, BackupFileState.Changed).ConfigureAwait(false);
        }

        return;
      }

      record.WriteBackupTags(copy, cover, Mark(job));
      using var content = File.OpenRead(copy);
      var file = await target.Write(drive, job.Path!, content, true, cancellationToken).ConfigureAwait(false);
      await backupRepository.Complete(job.RecordId, job.Path!, job.Fingerprint, file).ConfigureAwait(false);
    }, cancellationToken).ConfigureAwait(false);
  }

  private async Task<string?> ReadInterrupted(string drive, string path, BackupJob job, CancellationToken cancellationToken)
  {
    string? fingerprint = null;
    await WithCopy(drive, path, copy =>
    {
      fingerprint = InterruptedFingerprint(copy, job);
      return Task.CompletedTask;
    }, cancellationToken).ConfigureAwait(false);
    return fingerprint;
  }

  // returns the fingerprint of a file, which was written for the record, before the attempt was interrupted and could not be saved
  private static string? InterruptedFingerprint(string path, BackupJob job) =>
    RecordTagExtensions.ReadBackupMark(path)?.Split(':') is [var id, var fingerprint] && id == job.RecordId.ToString() && fingerprint != job.WrittenFingerprint
      ? fingerprint
      : null;

  private async Task WithCopy(string drive, string path, Func<string, Task> action, CancellationToken cancellationToken)
  {
    var copy = Path.Combine(Path.GetTempPath(), $"mml-backup-{Guid.NewGuid():N}.mp3");
    try
    {
      await target.Copy(drive, path, copy, cancellationToken).ConfigureAwait(false);
      await action(copy).ConfigureAwait(false);
    }
    finally
    {
      File.Delete(copy);
    }
  }

  private static BackupValues Values(BackupJob job, Record record) => record.ToBackupValues(job.Session, job.SessionName, job.FileName);

  private static string Mark(BackupJob job) => $"{job.RecordId}:{job.Fingerprint}";

  private static bool IsSame(BackupFile file, BackupFile written) => file.Size == written.Size && (file.ModifiedAt - written.ModifiedAt).Duration() <= DateTolerance;
}
