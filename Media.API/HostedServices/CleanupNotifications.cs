using Media.Application.Contracts.Repositories.Messaging;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Deletes notifications, whose validity ended. Runs on startup and then once an hour.
/// </summary>
public class CleanupNotifications(INotificationRepository repository, ILogger<CleanupNotifications> logger) : PeriodicWorker(TimeSpan.FromHours(1), logger)
{
  protected override Task Work(DateTime nowUtc, CancellationToken stoppingToken) => repository.RemoveExpired(nowUtc);
}
