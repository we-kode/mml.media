using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.Application.Types.Federation;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

internal class FederationWorker(
  FederationOptions options,
  IFederationTrustService trustService,
  IFederationJobProcessor jobProcessor,
  IFederationPeerRepository peerRepository,
  IFederationRecordReceiver receiver,
  IFederationAuditRepository auditRepository,
  ISettingRepository settingRepository,
  ILogger<FederationWorker> logger) : PeriodicWorker(TimeSpan.FromSeconds(15), logger)
{
  private static readonly TimeSpan MaintenanceInterval = TimeSpan.FromHours(6);
  private static readonly TimeSpan KeyRefreshAge = TimeSpan.FromDays(1);
  private DateTime nextMaintenance = DateTime.MinValue;

  protected override Task ExecuteAsync(CancellationToken stoppingToken) => options.IsEnabled ? base.ExecuteAsync(stoppingToken) : Task.CompletedTask;

  protected override async Task Work(DateTime nowUtc, CancellationToken stoppingToken)
  {
    if (nowUtc >= nextMaintenance)
    {
      await Maintain(nowUtc).ConfigureAwait(false);
      nextMaintenance = nowUtc.Add(MaintenanceInterval);
    }

    await jobProcessor.ProcessDue(nowUtc).ConfigureAwait(false);
  }

  private async Task Maintain(DateTime now)
  {
    await trustService.RotateKeys().ConfigureAwait(false);
    await trustService.AnnounceAddress().ConfigureAwait(false);
    await receiver.DiscardStale(now.AddDays(-options.UploadRetentionDays)).ConfigureAwait(false);

    var retentionDays = AuditRetention.Days(settingRepository.Get(AuditRetention.SettingKey, string.Empty));
    if (retentionDays > 0)
    {
      await auditRepository.DeleteOlderThan(now.AddDays(-retentionDays)).ConfigureAwait(false);
    }

    foreach (var peer in peerRepository.ListByState(PeerState.Requested, PeerState.ResponsePending, PeerState.Linked))
    {
      if (peer.JwksUpdatedAt.HasValue && now - peer.JwksUpdatedAt.Value < KeyRefreshAge)
      {
        continue;
      }

      try
      {
        await trustService.RefreshKeys(peer).ConfigureAwait(false);
      }
      catch (FederationException e)
      {
        logger.LogWarning("Public keys of partner '{Instance}' could not be refreshed: {Code}", peer.Instance, e.Code);
      }
    }
  }
}
