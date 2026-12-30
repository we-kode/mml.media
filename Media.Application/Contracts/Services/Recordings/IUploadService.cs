using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Recordings;

/// <summary>
/// Accepts uploaded files.
/// </summary>
public interface IUploadService
{
  /// <summary>
  /// Validates and stores an uploaded file and indexes it in the background.
  /// </summary>
  /// <param name="file">The file.</param>
  /// <param name="groups">Ids of the groups the record is assigned to.</param>
  /// <param name="tags">Metadata, which replace the tags of the file, or null.</param>
  /// <param name="cancellationToken">Cancels the upload before the file is indexed.</param>
  /// <returns>The error code or null, if the file is accepted.</returns>
  Task<string?> Upload(UploadFile file, List<Guid> groups, UploadTags? tags, CancellationToken cancellationToken);
}
