using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Application.Types.Federation;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Federation;

public class FederationSyncService(
  IFederationPeerRepository peerRepository,
  IFederationRuleRepository ruleRepository,
  IFederationLinkRepository linkRepository,
  IFederationJobRepository jobRepository,
  IFederationAuditLogger audit,
  IRecordRepository recordRepository,
  IFederationUploadStore uploadStore) : IFederationSyncService
{
  public async Task<SyncResult> Synchronize(IEnumerable<Guid> recordIds, IReadOnlyCollection<Guid>? peerIds = null, bool includeExcluded = false)
  {
    var ids = recordIds.Distinct().ToList();
    var peers = LinkedPeers(peerIds);
    var ownRecords = peers.Count == 0
      ? []
      : recordRepository.GetRecordsByIds(ids).Where(r => r.OwnerInstance == Env.INSTANCE).ToList();
    var ownIds = ownRecords.Select(r => r.RecordId).ToList();

    var jobs = new List<FederationJob>();
    foreach (var peer in peers)
    {
      if (includeExcluded && ownIds.Count > 0)
      {
        await linkRepository.Include(peer.PeerId, ownIds).ConfigureAwait(false);
      }

      var rules = ruleRepository.ListFor(peer.PeerId, SyncDirection.Outgoing).Items;
      if (rules.Count == 0)
      {
        continue;
      }

      var linked = linkRepository.LinkedRecordIds(peer.PeerId, ownIds);
      var pending = jobRepository.PendingRecordIds(peer.PeerId, FederationJobType.PushRecord, ownIds);
      var excluded = includeExcluded ? new HashSet<Guid>() : linkRepository.ExcludedRecordIds(peer.PeerId, ownIds);
      jobs.AddRange(ownRecords
        .Where(r => !linked.Contains(r.RecordId) && !pending.Contains(r.RecordId) && !excluded.Contains(r.RecordId))
        .Where(r => rules.MostSpecific(r.Artist, r.Album, r.Genre, r.Groups.Select(g => g.Id)) != null)
        .Select(r => new FederationJob
        {
          PeerId = peer.PeerId,
          Type = FederationJobType.PushRecord,
          RecordId = r.RecordId,
          TransactionId = Guid.NewGuid(),
        }));
    }

    if (jobs.Count > 0)
    {
      await audit.Announce(await jobRepository.EnqueueRange(jobs).ConfigureAwait(false)).ConfigureAwait(false);
    }

    var queuedRecords = jobs.Select(j => j.RecordId).Distinct().Count();
    return new SyncResult(jobs.Count, ids.Count - queuedRecords);
  }

  public async Task<SyncResult> Revoke(IEnumerable<Guid> recordIds, IReadOnlyCollection<Guid>? peerIds = null)
  {
    var ids = recordIds.Distinct().ToList();
    var peers = LinkedPeers(peerIds);
    var ownIds = peers.Count == 0
      ? []
      : recordRepository.GetRecordsByIds(ids).Where(r => r.OwnerInstance == Env.INSTANCE).Select(r => r.RecordId).ToList();

    var jobs = new List<FederationJob>();
    foreach (var peer in ownIds.Count == 0 ? [] : peers)
    {
      await linkRepository.Exclude(peer.PeerId, ownIds).ConfigureAwait(false);
      var cancelled = await jobRepository.CancelPush(peer.PeerId, ownIds).ConfigureAwait(false);
      foreach (var (_, entryId) in cancelled)
      {
        await audit.Resolve(entryId, "The synchronization was revoked.").ConfigureAwait(false);
      }

      // a cancelled transfer may finish meanwhile, so its record is removed on the partner as well.
      var pending = jobRepository.PendingRecordIds(peer.PeerId, FederationJobType.RevokeRecord, ownIds);
      jobs.AddRange(linkRepository.LinkedRecordIds(peer.PeerId, ownIds)
        .Union(cancelled.Select(c => c.RecordId))
        .Where(id => !pending.Contains(id))
        .Select(id => new FederationJob
        {
          PeerId = peer.PeerId,
          Type = FederationJobType.RevokeRecord,
          RecordId = id,
        }));
    }

    if (jobs.Count > 0)
    {
      await audit.Announce(await jobRepository.EnqueueRange(jobs).ConfigureAwait(false)).ConfigureAwait(false);
    }

    return new SyncResult(jobs.Count, ids.Count - jobs.Select(j => j.RecordId).Distinct().Count());
  }

  private IList<Peer> LinkedPeers(IReadOnlyCollection<Guid>? peerIds)
  {
    var peers = peerRepository.ListByState(PeerState.Linked);
    if (peerIds == null)
    {
      return peers;
    }

    if (peerIds.Any(id => peers.All(p => p.PeerId != id)))
    {
      throw new FederationException(FederationErrors.InvalidPeer);
    }

    return [.. peers.Where(p => peerIds.Contains(p.PeerId))];
  }

  public void AddProgress(IList<AuditEntry> entries)
  {
    var sent = jobRepository.Progress(entries.Where(e => e.Direction == SyncDirection.Outgoing).Select(e => e.EntryId));
    foreach (var entry in entries)
    {
      if (sent.TryGetValue(entry.EntryId, out var progress))
      {
        (entry.Transferred, entry.Size) = progress;
        continue;
      }

      if (entry is not { Direction: SyncDirection.Incoming, Action: AuditAction.RecordReceived, Status: AuditStatus.Pending, TransactionId: not null })
      {
        continue;
      }

      var sender = peerRepository.GetByInstance(entry.Instance);
      var session = sender == null ? null : uploadStore.Get(sender.PeerId, entry.TransactionId.Value);
      if (session != null)
      {
        entry.Transferred = session.Offset;
        entry.Size = session.Size;
      }
    }
  }
}
