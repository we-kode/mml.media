using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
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
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Federation;

public class FederationRecordSender(
  IFederationLinkRepository linkRepository,
  IFederationJobRepository jobRepository,
  IFederationClient client,
  IFederationAuditLogger audit,
  IFederationNotifier notifier,
  IRecordRepository recordRepository,
  ICoverLoader coverLoader,
  FederationOptions options) : IFederationRecordSender
{
  private const long Megabyte = 1024 * 1024;
  private const int MaxRestarts = 1;

  public async Task<FederationJobResult> Execute(FederationJob job, Peer peer)
  {
    if (peer.State != PeerState.Linked)
    {
      return FederationJobResult.Retry("Partner is not linked.");
    }

    return job.Type switch
    {
      FederationJobType.PushRecord => await Push(job, peer).ConfigureAwait(false),
      FederationJobType.UpdateRecord => await SendUpdate(job, peer).ConfigureAwait(false),
      FederationJobType.DeleteRecord => await SendDeletion(job, peer).ConfigureAwait(false),
      FederationJobType.RevokeRecord => await SendRevocation(job, peer).ConfigureAwait(false),
      _ => FederationJobResult.Failed($"Unsupported operation {job.Type}."),
    };
  }

  private async Task<FederationJobResult> Push(FederationJob job, Peer peer)
  {
    var record = job.RecordId.HasValue ? recordRepository.TryGetRecord(job.RecordId.Value) : null;
    if (record == null || record.OwnerInstance != Env.INSTANCE || linkRepository.GetByRecord(peer.PeerId, record.RecordId) != null)
    {
      return FederationJobResult.Success;
    }

    var transactionId = job.TransactionId ?? Guid.NewGuid();
    var path = recordRepository.GetFilePath(record.RecordId);
    var size = new FileInfo(path).Length;
    string sha256;
    await using (var file = File.OpenRead(path))
    {
      sha256 = Convert.ToHexString(await SHA256.HashDataAsync(file).ConfigureAwait(false));
    }

    // the partner answers with the number of bytes it received already, so an interrupted transfer is continued.
    using var startContent = await CreateContent(record, transactionId).ConfigureAwait(false);
    startContent.Add(new StringContent(size.ToString(CultureInfo.InvariantCulture)), "size");
    startContent.Add(new StringContent(sha256), "sha256");
    var (error, received) = await SendStep(peer, HttpMethod.Post, "records", startContent).ConfigureAwait(false);

    var restarts = 0;
    var maxSteps = 2 * (size / (options.ChunkSizeMb * Megabyte) + 1) + 10;
    while (error == null && received!.Status == ReceiveStatus.Pending)
    {
      await jobRepository.SetProgress(job.JobId, received.Offset, size).ConfigureAwait(false);
      await notifier.Progress(new TransferProgress(job.AuditEntryId, record.RecordId, peer.Instance, SyncDirection.Outgoing, received.Offset, size)).ConfigureAwait(false);
      if (--maxSteps < 0)
      {
        return FederationJobResult.Retry("The partner does not accept the transfer.");
      }

      if (received.Offset < size)
      {
        (error, received) = await SendChunk(peer, transactionId, path, received.Offset, size).ConfigureAwait(false);
        continue;
      }

      (error, received) = await SendStep(peer, HttpMethod.Post, $"records/{transactionId}/complete").ConfigureAwait(false);
      if (error == null && received!.Status == ReceiveStatus.Pending && received.Offset == 0 && ++restarts > MaxRestarts)
      {
        return FederationJobResult.Retry("The partner received a corrupted file.");
      }
    }

    if (error != null)
    {
      return error;
    }

    if (received!.Status == ReceiveStatus.Created && received.RecordId.HasValue)
    {
      await linkRepository.Create(new RecordLink
      {
        PeerId = peer.PeerId,
        LocalRecordId = record.RecordId,
        RemoteRecordId = received.RecordId.Value,
        Direction = SyncDirection.Outgoing,
        TransactionId = transactionId,
      }).ConfigureAwait(false);
      await audit.Log(AuditAction.RecordPushed, AuditStatus.Success, Env.INSTANCE, peer.Instance, transactionId, [record.RecordId], entryId: job.AuditEntryId).ConfigureAwait(false);
    }
    else
    {
      await audit.Log(AuditAction.RecordPushed, AuditStatus.Skipped, Env.INSTANCE, peer.Instance, transactionId, [record.RecordId],
        $"Record '{record.Title}' exists already on the partner.", job.AuditEntryId).ConfigureAwait(false);
    }

    return FederationJobResult.Success;
  }

  private async Task<(FederationJobResult? Error, ReceiveResult? Received)> SendChunk(Peer peer, Guid transactionId, string path, long offset, long size)
  {
    var length = (int)Math.Min(options.ChunkSizeMb * Megabyte, size - offset);
    var buffer = ArrayPool<byte>.Shared.Rent(length);
    try
    {
      await using (var file = File.OpenRead(path))
      {
        file.Seek(offset, SeekOrigin.Begin);
        await file.ReadExactlyAsync(buffer.AsMemory(0, length)).ConfigureAwait(false);
      }

      using var content = new ByteArrayContent(buffer, 0, length);
      content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
      return await SendStep(peer, HttpMethod.Post, $"records/{transactionId}/content?offset={offset}", content).ConfigureAwait(false);
    }
    finally
    {
      ArrayPool<byte>.Shared.Return(buffer);
    }
  }

  private async Task<(FederationJobResult? Error, ReceiveResult? Received)> SendStep(Peer peer, HttpMethod method, string path, HttpContent? content = null)
  {
    using var response = await client.Send(peer.Endpoint, peer.Instance, method, path, content).ConfigureAwait(false);

    // a conflict contains the offset the partner expects next.
    if (response.StatusCode != HttpStatusCode.Conflict)
    {
      var result = FederationJobResult.FromResponse(response);
      if (result != FederationJobResult.Success)
      {
        return (result, null);
      }
    }

    var received = await response.Content.ReadFromJsonAsync<ReceiveResult>().ConfigureAwait(false);
    return received == null ? (FederationJobResult.Retry("The partner returned an invalid answer."), null) : (null, received);
  }

  private async Task<FederationJobResult> SendUpdate(FederationJob job, Peer peer)
  {
    var record = job.RecordId.HasValue ? recordRepository.TryGetRecord(job.RecordId.Value) : null;
    var link = record == null ? null : linkRepository.GetByRecord(peer.PeerId, record.RecordId);
    if (record == null || link == null)
    {
      return FederationJobResult.Success;
    }

    using var content = await CreateContent(record, link.TransactionId).ConfigureAwait(false);
    using var response = await client.Send(peer.Endpoint, peer.Instance, HttpMethod.Post, $"records/{link.TransactionId}", content).ConfigureAwait(false);

    // the partner may have removed the record, which the owner is not informed about.
    var result = FederationJobResult.FromResponse(response, notFoundIsSuccess: true);
    if (response.IsSuccessStatusCode)
    {
      await linkRepository.Touch(link.LinkId).ConfigureAwait(false);
      await audit.Log(AuditAction.RecordUpdated, AuditStatus.Success, Env.INSTANCE, peer.Instance, link.TransactionId, [record.RecordId], entryId: job.AuditEntryId).ConfigureAwait(false);
    }

    return result;
  }

  private async Task<FederationJobResult> SendDeletion(FederationJob job, Peer peer)
  {
    if (!job.TransactionId.HasValue)
    {
      return FederationJobResult.Success;
    }

    using var response = await client.Send(peer.Endpoint, peer.Instance, HttpMethod.Delete, $"records/{job.TransactionId}").ConfigureAwait(false);
    var result = FederationJobResult.FromResponse(response, notFoundIsSuccess: true);
    if (result == FederationJobResult.Success)
    {
      await audit.Log(AuditAction.RecordDeleted, AuditStatus.Success, Env.INSTANCE, peer.Instance, job.TransactionId,
        job.RecordId.HasValue ? [job.RecordId.Value] : null, entryId: job.AuditEntryId).ConfigureAwait(false);
    }

    return result;
  }

  private async Task<FederationJobResult> SendRevocation(FederationJob job, Peer peer)
  {
    var link = job.RecordId.HasValue ? linkRepository.GetByRecord(peer.PeerId, job.RecordId.Value) : null;
    if (link == null || link.Direction != SyncDirection.Outgoing)
    {
      return FederationJobResult.Success;
    }

    using var response = await client.Send(peer.Endpoint, peer.Instance, HttpMethod.Delete, $"records/{link.TransactionId}").ConfigureAwait(false);
    var result = FederationJobResult.FromResponse(response, notFoundIsSuccess: true);
    if (result == FederationJobResult.Success)
    {
      await linkRepository.Delete(peer.PeerId, link.LocalRecordId).ConfigureAwait(false);
      await audit.Log(AuditAction.RecordRevoked, AuditStatus.Success, Env.INSTANCE, peer.Instance, link.TransactionId,
        [link.LocalRecordId], entryId: job.AuditEntryId).ConfigureAwait(false);
    }

    return result;
  }

  private async Task<MultipartFormDataContent> CreateContent(Record record, Guid transactionId)
  {
    var metadata = new SyncedRecord
    {
      OwnerRecordId = record.RecordId,
      Checksum = record.Checksum ?? string.Empty,
      Title = record.Title,
      Artist = record.Artist,
      Album = record.Album,
      Genre = record.Genre,
      Language = record.Language,
      TrackNumber = record.TrackNumber,
      Date = record.Date,
      Duration = TimeSpan.FromMilliseconds(record.Duration),
      Bitrate = record.Bitrate,
    };

    var content = new MultipartFormDataContent
    {
      { new StringContent(transactionId.ToString()), "transactionId" },
      { new StringContent(JsonSerializer.Serialize(metadata, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"), "metadata" },
    };

    var cover = string.IsNullOrEmpty(record.Cover) ? null : await coverLoader.Load(record.Cover).ConfigureAwait(false);
    if (cover != null)
    {
      content.Add(new ByteArrayContent(cover), "cover", record.Cover!);
    }

    return content;
  }
}
