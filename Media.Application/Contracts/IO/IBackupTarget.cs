using Media.Application.Models.Backup;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.IO;

/// <summary>
/// The folder records are backed up to. It never deletes files of the folder except its own temporary ones.
/// </summary>
public interface IBackupTarget
{
  /// <summary>
  /// Checks the folder without changing it.
  /// </summary>
  /// <param name="connectedDrive">The connected drive or null, if none was connected yet.</param>
  Task<BackupTargetStatus> Check(string? connectedDrive);

  /// <summary>
  /// Checks that files can be written in the folder and returns its drive, by which the folder is recognized later. No file stays in the folder.
  /// </summary>
  /// <param name="connectedDrive">The connected drive or null, if none was connected yet.</param>
  /// <param name="replace">Whether another drive than the connected one is accepted.</param>
  /// <returns>The status and the drive, which is null if the folder can not be connected.</returns>
  Task<(BackupTargetStatus Status, string? Drive)> Connect(string? connectedDrive, bool replace);

  /// <summary>
  /// Returns the file at the path or null, if it does not exist.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder.</param>
  /// <exception cref="IOException">If the connected drive is not available.</exception>
  /// <exception cref="UnauthorizedAccessException">If the path leaves the folder or may not be read.</exception>
  BackupFile? Find(string connectedDrive, string path);

  /// <summary>
  /// Returns whether a file or folder exists at the path. Unlike <see cref="Find"/> it does not wait for a drive, which does not answer.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder.</param>
  /// <exception cref="IOException">If the connected drive is not available.</exception>
  Task<bool> Exists(string connectedDrive, string path);

  /// <summary>
  /// Returns the folders and MP3 files of a folder by their names, without links and hidden ones.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder or an empty text for the folder itself.</param>
  /// <returns>The entries or null, if the folder does not exist.</returns>
  /// <exception cref="IOException">If the connected drive is not available.</exception>
  Task<IList<BackupEntry>?> List(string connectedDrive, string path);

  /// <summary>
  /// Moves a file and creates missing folders. Existing files are not replaced.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder.</param>
  /// <param name="newPath">The new path within the folder.</param>
  void Move(string connectedDrive, string path, string newPath);

  /// <summary>
  /// Copies a file of the folder.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder.</param>
  /// <param name="targetPath">Path outside of the folder to copy the file to.</param>
  /// <param name="cancellationToken">Cancels the copy.</param>
  Task Copy(string connectedDrive, string path, string targetPath, CancellationToken cancellationToken);

  /// <summary>
  /// Writes a file and creates missing folders. The file gets its name after it was written completely.
  /// </summary>
  /// <param name="connectedDrive">The connected drive.</param>
  /// <param name="path">The path within the folder.</param>
  /// <param name="content">The content.</param>
  /// <param name="replace">Whether an existing file is replaced.</param>
  /// <param name="cancellationToken">Cancels the writing.</param>
  /// <returns>The written file.</returns>
  Task<BackupFile> Write(string connectedDrive, string path, Stream content, bool replace, CancellationToken cancellationToken);
}
