using Media.Application.Models.Backup;
using Media.Application.Types.Backup;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Backup;

/// <summary>
/// Manages the links of records to their files in the backup folder.
/// </summary>
public interface IRecordBackupService
{
  /// <summary>
  /// Returns the backup of a record or null, if the record does not exist.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task<BackupDetails?> Get(Guid recordId);

  /// <summary>
  /// Backs records up, which have no backup yet. Their paths are created with the rule.
  /// </summary>
  /// <param name="recordIds">The records.</param>
  Task Create(IReadOnlyCollection<Guid> recordIds);

  /// <summary>
  /// Backs a record up to a new file.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">Path of the new file.</param>
  /// <exception cref="IOException">If the backup folder is not available.</exception>
  Task<BackupLinkResult> Create(Guid recordId, string path);

  /// <summary>
  /// Links a record to an existing file, whose tags are replaced afterwards. An existing link of the record is replaced.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="path">Path of the file.</param>
  /// <exception cref="IOException">If the backup folder is not available.</exception>
  Task<BackupLinkResult> Link(Guid recordId, string path);

  /// <summary>
  /// Removes the link. The file is kept.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task Unlink(Guid recordId);

  /// <summary>
  /// Tries to write the file again at once. A missing file is created and the tags of a file changed by someone else are replaced.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task<BackupLinkResult> Retry(Guid recordId);

  /// <summary>
  /// Moves the file to the path of the current rule.
  /// </summary>
  /// <param name="recordId">The record.</param>
  Task<BackupLinkResult> Rename(Guid recordId);

  /// <summary>
  /// Returns the folders and MP3 files of a folder of the backup.
  /// </summary>
  /// <param name="path">Path of the folder, empty for the backup folder itself.</param>
  /// <returns>The entries or null, if the folder does not exist or is not allowed.</returns>
  /// <exception cref="IOException">If the backup folder is not available.</exception>
  Task<IList<BackupEntry>?> Browse(string path);
}
