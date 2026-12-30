using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Federation;
using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Federation;

public partial class FederationRecordReceiver(
  IFederationPeerRepository peerRepository,
  IFederationRuleRepository ruleRepository,
  IFederationLinkRepository linkRepository,
  IFederationAuditLogger audit,
  IFederationAuditRepository auditRepository,
  IFederationNotifier notifier,
  IRecordRepository recordRepository,
  IRecordService recordService,
  ICoverLoader coverLoader,
  IFederationUploadStore uploadStore,
  IAudioInspector audioInspector,
  FederationOptions options) : IFederationRecordReceiver
{
  private const string RecordsPath = "/records";
  private const long Megabyte = 1024 * 1024;

  public async Task<ReceiveResult> StartReceive(Peer peer, Guid transactionId, SyncedRecord record, long size, string sha256, byte[]? cover)
  {
    Validate(record, cover);
    if (size <= 0 || size > options.MaxRecordSizeMb * Megabyte || !Sha256Pattern().IsMatch(sha256))
    {
      throw new FederationException(FederationErrors.InvalidRecord);
    }

    var existingLink = linkRepository.GetByTransaction(peer.PeerId, transactionId);
    if (existingLink != null)
    {
      return new ReceiveResult(ReceiveStatus.Created, existingLink.LocalRecordId);
    }

    if (await SkipIfIndexed(peer, transactionId, record).ConfigureAwait(false))
    {
      return new ReceiveResult(ReceiveStatus.Skipped, null);
    }

    if (uploadStore.Get(peer.PeerId, transactionId) == null && uploadStore.Count(peer.PeerId) >= options.MaxOpenTransfers)
    {
      throw new FederationException(FederationErrors.TooManyTransfers);
    }

    var session = await uploadStore.Start(peer.PeerId, transactionId, record, size, sha256, cover).ConfigureAwait(false);

    // the audit log shows the transfer as pending until it is finished.
    if (auditRepository.FindPending(AuditAction.RecordReceived, peer.Instance, transactionId) == null)
    {
      await audit.Log(AuditAction.RecordReceived, AuditStatus.Pending, peer.Instance, Env.INSTANCE, transactionId,
        message: $"Record '{record.Title}' is being received.").ConfigureAwait(false);
    }

    await ReportReceived(peer, transactionId, session.Offset, size).ConfigureAwait(false);
    return ReceiveResult.Pending(session.Offset);
  }

  public async Task<(bool Accepted, long Offset)> AppendChunk(Peer peer, Guid transactionId, long offset, Stream data)
  {
    var result = await uploadStore.Append(peer.PeerId, transactionId, offset, data).ConfigureAwait(false);
    var session = result.Accepted ? uploadStore.Get(peer.PeerId, transactionId) : null;
    if (session != null)
    {
      await ReportReceived(peer, transactionId, result.Offset, session.Size).ConfigureAwait(false);
    }

    return result;
  }

  public async Task DiscardStale(DateTime before)
  {
    foreach (var (peerId, transactionId) in uploadStore.RemoveStale(before))
    {
      var sender = peerRepository.Get(peerId);
      var entryId = sender == null ? null : auditRepository.FindPending(AuditAction.RecordReceived, sender.Instance, transactionId);
      if (sender != null && entryId.HasValue)
      {
        await audit.Log(AuditAction.RecordReceived, AuditStatus.Failed, sender.Instance, Env.INSTANCE, transactionId,
          message: "The transfer was discarded, because the partner did not continue it.", entryId: entryId).ConfigureAwait(false);
      }
    }
  }

  public async Task<ReceiveResult> CompleteReceive(Peer peer, Guid transactionId)
  {
    var existingLink = linkRepository.GetByTransaction(peer.PeerId, transactionId);
    if (existingLink != null)
    {
      return new ReceiveResult(ReceiveStatus.Created, existingLink.LocalRecordId);
    }

    var session = uploadStore.Get(peer.PeerId, transactionId) ?? throw new FederationException(FederationErrors.NotFound);
    var entryId = auditRepository.FindPending(AuditAction.RecordReceived, peer.Instance, transactionId);
    if (!await uploadStore.IsComplete(session).ConfigureAwait(false))
    {
      // a complete file with a wrong hash is corrupted, so the transfer starts again.
      if (session.Offset >= session.Size)
      {
        uploadStore.Reset(session);
        return ReceiveResult.Pending(0);
      }

      return ReceiveResult.Pending(session.Offset);
    }

    bool isMp3;
    await using (var data = uploadStore.OpenData(session))
    {
      isMp3 = audioInspector.IsMp3(data);
    }

    if (!isMp3)
    {
      uploadStore.Remove(peer.PeerId, transactionId);
      await audit.Log(AuditAction.RecordReceived, AuditStatus.Failed, peer.Instance, Env.INSTANCE, transactionId,
        message: $"Record '{session.Metadata.Title}' is no mp3 file.", entryId: entryId).ConfigureAwait(false);
      throw new FederationException(FederationErrors.InvalidRecord);
    }

    var record = session.Metadata;
    if (await SkipIfIndexed(peer, transactionId, record).ConfigureAwait(false))
    {
      return new ReceiveResult(ReceiveStatus.Skipped, null);
    }

    // the checksum of the owner is kept, so the same file uploaded on this instance is detected as duplicate.
    // an existing file is never replaced, e.g. when the same file is indexed on this instance meanwhile.
    var checksum = record.Checksum;
    if (!uploadStore.MoveData(session, Path.Combine(RecordsPath, checksum)))
    {
      uploadStore.Remove(peer.PeerId, transactionId);
      await audit.Log(AuditAction.RecordReceived, AuditStatus.Skipped, peer.Instance, Env.INSTANCE, transactionId,
        message: $"Record '{record.Title}' exists already as file.", entryId: entryId).ConfigureAwait(false);
      return new ReceiveResult(ReceiveStatus.Skipped, null);
    }

    var coverFileName = await coverLoader.Save(await uploadStore.ReadCover(session).ConfigureAwait(false)).ConfigureAwait(false);
    uploadStore.Remove(peer.PeerId, transactionId);
    var groups = ruleRepository.ListFor(peer.PeerId, SyncDirection.Incoming).Items
      .MostSpecific(record.Artist, record.Album, record.Genre)?.Groups.Select(g => g.Id).ToList() ?? [];

    await recordService.SaveMetaData(new RecordMetaData
    {
      Title = record.Title,
      Artist = record.Artist,
      Album = record.Album,
      Genre = record.Genre,
      Language = record.Language,
      TrackNumber = record.TrackNumber,
      Date = record.Date.ToUniversalTime(),
      Duration = record.Duration,
      Bitrate = record.Bitrate,
      Checksum = checksum,
      PhysicalFilePath = $"{RecordsPath}/",
      OriginalFileName = record.Title,
      Cover = coverFileName,
      OwnerInstance = peer.Instance,
    }, groups).ConfigureAwait(false);

    var recordId = recordRepository.GetRecordIdByChecksum(checksum)
      ?? throw new InvalidOperationException("Received record was not stored.");
    await linkRepository.Create(new RecordLink
    {
      PeerId = peer.PeerId,
      LocalRecordId = recordId,
      RemoteRecordId = record.OwnerRecordId,
      Direction = SyncDirection.Incoming,
      TransactionId = transactionId,
    }).ConfigureAwait(false);

    await audit.Log(AuditAction.RecordReceived, AuditStatus.Success, peer.Instance, Env.INSTANCE, transactionId, [recordId],
      groups.Count == 0 ? $"Record '{record.Title}' is not assigned to any group." : null, entryId).ConfigureAwait(false);
    return new ReceiveResult(ReceiveStatus.Created, recordId);
  }

  public async Task<bool> ReceiveUpdate(Peer peer, Guid transactionId, SyncedRecord record, byte[]? cover)
  {
    Validate(record, cover, validateFile: false);
    var link = linkRepository.GetByTransaction(peer.PeerId, transactionId);
    if (link == null || link.Direction != SyncDirection.Incoming)
    {
      return false;
    }

    await recordService.UpdateFromOwner(new Record(link.LocalRecordId, record.Title, peer.Instance)
    {
      Artist = record.Artist,
      Album = record.Album,
      Genre = record.Genre,
      Language = record.Language,
      TrackNumber = record.TrackNumber,
      Date = record.Date.ToUniversalTime(),
    }, cover ?? []).ConfigureAwait(false);
    await linkRepository.Touch(link.LinkId).ConfigureAwait(false);
    await audit.Log(AuditAction.RecordUpdated, AuditStatus.Success, peer.Instance, Env.INSTANCE, transactionId, [link.LocalRecordId]).ConfigureAwait(false);
    return true;
  }

  public async Task<bool> ReceiveDeletion(Peer peer, Guid transactionId)
  {
    var link = linkRepository.GetByTransaction(peer.PeerId, transactionId);
    if (link == null || link.Direction != SyncDirection.Incoming)
    {
      return false;
    }

    await recordService.DeleteRecord(link.LocalRecordId, removeLocked: true).ConfigureAwait(false);
    await audit.Log(AuditAction.RecordDeleted, AuditStatus.Success, peer.Instance, Env.INSTANCE, transactionId, [link.LocalRecordId]).ConfigureAwait(false);
    return true;
  }

  private static void Validate(SyncedRecord record, byte[]? cover, bool validateFile = true)
  {
    if ((validateFile && !ChecksumPattern().IsMatch(record.Checksum))
      || string.IsNullOrWhiteSpace(record.Title)
      || record.Duration < TimeSpan.Zero
      || record.Bitrate < 0
      || record.TrackNumber < 0
      || (cover != null && !IsImage(cover)))
    {
      throw new FederationException(FederationErrors.InvalidRecord);
    }
  }

  private static bool IsImage(byte[] data)
  {
    if (data.Length == 0)
    {
      return false;
    }

    return data.AsSpan().StartsWith((byte[])[0xFF, 0xD8, 0xFF])
      || data.AsSpan().StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47])
      || data.AsSpan().StartsWith("GIF8"u8)
      || (data.Length > 12 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8) && data.AsSpan(8, 4).SequenceEqual("WEBP"u8));
  }

  private async Task<bool> SkipIfIndexed(Peer peer, Guid transactionId, SyncedRecord record)
  {
    if (!recordRepository.IsIndexed(record.Checksum))
    {
      return false;
    }

    uploadStore.Remove(peer.PeerId, transactionId);
    await audit.Log(AuditAction.RecordReceived, AuditStatus.Skipped, peer.Instance, Env.INSTANCE, transactionId,
      message: $"Record '{record.Title}' exists already.", entryId: auditRepository.FindPending(AuditAction.RecordReceived, peer.Instance, transactionId)).ConfigureAwait(false);
    return true;
  }

  private async Task ReportReceived(Peer peer, Guid transactionId, long transferred, long size)
  {
    var entryId = auditRepository.FindPending(AuditAction.RecordReceived, peer.Instance, transactionId);
    await notifier.Progress(new TransferProgress(entryId, null, peer.Instance, SyncDirection.Incoming, transferred, size)).ConfigureAwait(false);
  }

  [GeneratedRegex("^[0-9a-fA-F]{40}$")]
  private static partial Regex ChecksumPattern();

  [GeneratedRegex("^[0-9a-fA-F]{64}$")]
  private static partial Regex Sha256Pattern();
}
