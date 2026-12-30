using Media.API.Extensions;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Sharing;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Deletes share links, which are expired or used without a listen grant, and tokens of shared searches, which were not opened for the configured number of days. Runs on startup and
/// then once an hour.
/// </summary>
public class CleanupShareLinks(IShareLinkRepository repository, IShareQueryRepository queryRepository, ISettingRepository settingRepository, ILogger<CleanupShareLinks> logger) : PeriodicWorker(TimeSpan.FromHours(1), logger)
{
  protected override async Task Work(DateTime nowUtc, CancellationToken stoppingToken)
  {
    await repository.RemoveExpired(nowUtc).ConfigureAwait(false);
    await queryRepository.RemoveUnused(nowUtc.AddDays(-settingRepository.LoadShareSettings().SearchLinkRetentionDays)).ConfigureAwait(false);
  }
}
