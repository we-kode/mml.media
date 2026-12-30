using Media.Application.Models.Backup;
using Media.Application.Types.Backup;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.Backup;

/// <summary>
/// Stores the links of records to their files in the backup folder.
/// </summary>
public interface IBackupRepository
{
  /// <summary>
  /// Returns the linked records, whose metadata differ from the ones written to their file last, not yet written ones first.
  /// </summary>
  /// <param name="now">The current date.</param>
  /// <param name="take">Maximum number of records.</param>
  Task<IList<BackupJob>> Due(DateTime now, int take);

  /// <summary>
  /// Reserves the path for the file of the record.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">The path.</param>
  /// <returns>False, if the path is used by another record.</returns>
  Task<bool> Reserve(Guid recordId, string path);

  /// <summary>
  /// Saves that the file was written.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">Path of the file. Nothing is saved, if the record was linked to another file meanwhile.</param>
  /// <param name="fingerprint">Fingerprint of the written metadata.</param>
  /// <param name="file">The written file.</param>
  Task Complete(Guid recordId, string path, string fingerprint, BackupFile file);

  /// <summary>
  /// Changes the state of the file.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="state">The new state.</param>
  Task SetState(Guid recordId, BackupFileState state);

  /// <summary>
  /// Postpones the next attempt.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="nextAttemptAt">Date of the next attempt.</param>
  /// <param name="error">Code of the error or null, if the attempt did not fail.</param>
  Task Postpone(Guid recordId, DateTime nextAttemptAt, string? error = null);

  /// <summary>
  /// Returns the number following the last session of the day, 1 for the first one.
  /// </summary>
  /// <param name="date">The day.</param>
  Task<int> NextSession(DateOnly date);

  /// <summary>
  /// Returns the link of a record or null, if it has none.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task<BackupLink?> Get(Guid recordId);

  /// <summary>
  /// Adds links for the records, which have none.
  /// </summary>
  /// <param name="recordIds">The records.</param>
  Task Add(IReadOnlyCollection<Guid> recordIds);

  /// <summary>
  /// Links a record to an existing file, whose tags are written afterwards.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">Path of the file.</param>
  Task Link(Guid recordId, string path);

  /// <summary>
  /// Removes the link of a record.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task Remove(Guid recordId);

  /// <summary>
  /// Allows to write the file again at once.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="state">State of the file: a missing one is created and a changed one is accepted.</param>
  Task Restart(Guid recordId, BackupFileState state);

  /// <summary>
  /// Requests to move the file to the path of the current rule.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <returns>False, if the record has no written file.</returns>
  Task<bool> RequestRename(Guid recordId);

  /// <summary>
  /// Saves the new path of a moved file or that it was not necessary to move it.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">The path.</param>
  Task Renamed(Guid recordId, string path);

  /// <summary>
  /// Returns whether another record uses the path.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">The path.</param>
  Task<bool> IsUsed(Guid recordId, string path);

  /// <summary>
  /// Returns the paths in lower case, which are linked to a record.
  /// </summary>
  /// <param name="paths">The paths.</param>
  Task<ISet<string>> Used(IEnumerable<string> paths);

  /// <summary>
  /// Returns the number of records, whose backup is not complete.
  /// </summary>
  Task<BackupCounts> Counts();
}
