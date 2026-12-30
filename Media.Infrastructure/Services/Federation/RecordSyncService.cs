using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Federation;

public class RecordSyncService(
  IFederationSyncService syncService,
  IFederationLinkRepository linkRepository,
  IFederationJobRepository jobRepository,
  IRecordRepository recordRepository) : IRecordSyncService
{
  public async Task<SyncResult> Synchronize(IList<Guid> recordIds, IEnumerable<RecordFolder> folders, IReadOnlyCollection<Guid>? peerIds)
  {
    var folderRecordIds = folders.SelectMany(recordRepository.GetRecords).Except(recordIds).ToList();
    var selected = await syncService.Synchronize(recordIds, peerIds, includeExcluded: true).ConfigureAwait(false);
    var fromFolders = folderRecordIds.Count == 0 ? new SyncResult(0, 0) : await syncService.Synchronize(folderRecordIds, peerIds).ConfigureAwait(false);
    return new SyncResult(selected.Queued + fromFolders.Queued, selected.Skipped + fromFolders.Skipped);
  }

  public Task<SyncResult> Revoke(IList<Guid> recordIds, IEnumerable<RecordFolder> folders, IReadOnlyCollection<Guid>? peerIds) =>
    syncService.Revoke(recordIds.Concat(folders.SelectMany(recordRepository.GetRecords)), peerIds);

  public RecordSyncInfo Info(Guid recordId) => new()
  {
    Links = linkRepository.ListByRecord(recordId),
    Problems = jobRepository.ListProblems(recordId),
    Transfers = jobRepository.ListTransfers(recordId),
    Exclusions = linkRepository.ListExclusions(recordId),
  };
}
