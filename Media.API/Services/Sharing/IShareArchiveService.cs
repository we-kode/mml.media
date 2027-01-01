using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

/// <summary>
/// Provides the files of shared records for download.
/// </summary>
public interface IShareArchiveService
{
  /// <summary>
  /// Opens the file of a record.
  /// </summary>
  /// <param name="recordId">Id of the record.</param>
  /// <returns>The opened file or null, if the record or its file does not exist.</returns>
  RecordStream? Open(Guid recordId);

  /// <summary>
  /// Adds the current metadata of a record as tags to its opened file, if it is an MP3 file.
  /// </summary>
  /// <param name="stream">The opened file.</param>
  /// <param name="record">The record.</param>
  /// <returns>The file with its tags. The opened file is disposed with it.</returns>
  Task<Stream> Tag(RecordStream stream, Record record);

  /// <summary>
  /// Writes the files of records with their current metadata as tags as zip archive. Records without file are skipped.
  /// </summary>
  /// <param name="recordIds">Ids of the records.</param>
  /// <param name="target">Stream the archive is written to.</param>
  /// <param name="cancellationToken">Cancels the writing.</param>
  Task WriteZip(IEnumerable<Guid> recordIds, Stream target, CancellationToken cancellationToken);
}
