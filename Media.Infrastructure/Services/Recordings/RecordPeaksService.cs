using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Recordings;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Recordings;

public class RecordPeaksService(IRecordRepository repository, IAudioPeaks audioPeaks, IMemoryCache cache, ILogger<RecordPeaksService> logger) : IRecordPeaksService
{
  /// <summary>
  /// Time, in which requests do not measure a record again, whose measuring failed.
  /// </summary>
  internal static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

  // seconds of audio one peak stands for, so long records can be scrolled through in detail
  private const double SecondsPerPeak = 2;

  /// <summary>
  /// Fewest peaks of a record, so short records still fill a waveform.
  /// </summary>
  internal const int MinPeaks = 200;

  /// <summary>
  /// Most peaks of a record (about five and a half hours).
  /// </summary>
  internal const int MaxPeaks = 10_000;

  /// <summary>
  /// Returns the number of peaks of a record with the <paramref name="duration"/>.
  /// </summary>
  /// <param name="duration">Duration of the record.</param>
  /// <returns>The number of peaks.</returns>
  internal static int Count(TimeSpan duration) => Math.Clamp((int)Math.Ceiling(duration.TotalSeconds / SecondsPerPeak), MinPeaks, MaxPeaks);

  public async Task<byte[]> Get(Guid id, CancellationToken cancellationToken)
  {
    var stored = repository.Peaks(id);
    if (stored != null)
    {
      return stored;
    }

    // a broken file is not measured again on every request
    return cache.TryGetValue(FailedKey(id), out _) ? [] : await Measure(id, cancellationToken).ConfigureAwait(false);
  }

  public async Task<byte[]> Measure(Guid id, CancellationToken cancellationToken)
  {
    byte[] peaks;
    try
    {
      var (path, duration) = repository.AudioFile(id);
      peaks = await audioPeaks.Compute(path, duration, Count(duration), cancellationToken).ConfigureAwait(false);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      logger.LogWarning(e, "The peaks of the record {Id} could not be measured.", id);
      cache.Set(FailedKey(id), true, RetryAfter);
      return [];
    }

    cache.Remove(FailedKey(id));
    try
    {
      repository.SavePeaks(id, peaks);
    }
    catch (Exception e)
    {
      // e.g. a concurrent request stored them first; the measured peaks are valid anyway
      logger.LogWarning(e, "The peaks of the record {Id} could not be stored.", id);
    }

    return peaks;
  }

  private static string FailedKey(Guid id) => $"peaks-failed:{id}";
}
