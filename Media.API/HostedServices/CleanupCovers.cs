using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Library;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Deletes cover files, which belong neither to a cover of the library nor to a record. Runs on startup and then once a day.
/// </summary>
public class CleanupCovers(ICoverRepository coverRepository, ICoverLoader coverLoader, ILogger<CleanupCovers> logger) : PeriodicWorker(TimeSpan.FromDays(1), logger)
{
  // covers are saved before the record is stored, so recently written files are kept.
  private static readonly TimeSpan MinAge = TimeSpan.FromHours(1);

  protected override Task Work(DateTime nowUtc, CancellationToken stoppingToken)
  {
    Cleanup();
    return Task.CompletedTask;
  }

  /// <summary>
  /// Deletes all cover files older than one hour, which belong neither to a cover of the library nor to a record.
  /// </summary>
  public void Cleanup()
  {
    var used = coverRepository.UsedFiles();
    foreach (var fileName in coverLoader.List(DateTime.UtcNow - MinAge).Where(name => !used.Contains(name)).ToList())
    {
      coverLoader.Delete(fileName);
    }
  }
}
