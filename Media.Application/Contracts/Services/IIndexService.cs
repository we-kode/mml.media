using Media.Application.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services;

/// <summary>
/// Service which indexes uploaded files and extracts metadata from them. It also moves indexed files to a permanent location and deletes the original file from the temporary location.
/// </summary>
public interface IIndexService
{
  /// <summary>
  /// Indexes one file and extracts metadata from it. It also moves indexed files to a permanent location and deletes the original file from the temporary location.
  /// </summary>
  /// <param name="fileName">The name of the file, optionally with its folder in the temporary location.</param>
  /// <param name="modifiedAt">Last modification date of file.</param>
  /// <param name="groups">Group ids to which the file will be assigned to.</param>
  /// <param name="tags">Metadata, which replace the tags of the file, or null.</param>
  /// <param name="backup">Requests the backup of the record or null.</param>
  Task IndexFile(string fileName, DateTime modifiedAt, List<Guid> groups, UploadTags? tags, UploadBackup? backup = null);

  /// <summary>
  /// Returns whether the file is already part of the library.
  /// </summary>
  /// <param name="path">Path of the file.</param>
  bool IsIndexed(string path);
}
