using Media.Application.Models.Federation;
using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Federation;

/// <summary>
/// Synchronizes records and folders selected by an admin with partner instances.
/// </summary>
public interface IRecordSyncService
{
  /// <summary>
  /// Sends the own records to the partners with a matching outgoing rule. The records are sent even if their synchronization was revoked,
  /// other records of the folders are not.
  /// </summary>
  /// <param name="recordIds">Ids of the records.</param>
  /// <param name="folders">The folders.</param>
  /// <param name="peerIds">The partners or null for all linked partners.</param>
  Task<SyncResult> Synchronize(IList<Guid> recordIds, IEnumerable<RecordFolder> folders, IReadOnlyCollection<Guid>? peerIds);

  /// <summary>
  /// Revokes the synchronization of the own records and of the records of the folders.
  /// </summary>
  /// <param name="recordIds">Ids of the records.</param>
  /// <param name="folders">The folders.</param>
  /// <param name="peerIds">The partners or null for all linked partners.</param>
  Task<SyncResult> Revoke(IList<Guid> recordIds, IEnumerable<RecordFolder> folders, IReadOnlyCollection<Guid>? peerIds);

  /// <summary>
  /// Returns the partners a record was sent to or received from and the failed operations.
  /// </summary>
  /// <param name="recordId">Id of the record.</param>
  RecordSyncInfo Info(Guid recordId);
}
