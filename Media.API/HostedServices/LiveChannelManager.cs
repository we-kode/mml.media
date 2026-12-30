using Media.API.Services.Livestreaming;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Starts and stops the publishers of livestreams, whose source Media connects itself. Sound cards run while their livestream is started,
/// sources connected on demand while somebody listens and a short time after, and the transcoding of encoders while they send.
/// A changed source restarts its publisher. Failures and restarts of the publishers are reported to the state and the admins.
/// </summary>
public class LiveChannelManager(
  ILivestreamRepository repository,
  ILivestreamReconciler reconciler,
  LivestreamPublisherFactory factory,
  ILivestreamNotifier notifier,
  ILoggerFactory loggerFactory,
  Func<LivestreamSettings, LivestreamPublisher>? createPublisher = null) : BackgroundService, ILivestreamDemand
{
  /// <summary>
  /// Time a source connected on demand keeps running after a listener was admitted, until MediaMTX reports the listener.
  /// </summary>
  public static readonly TimeSpan DemandTime = TimeSpan.FromSeconds(60);

  /// <summary>
  /// Time a source connected on demand keeps running after the last listener left.
  /// </summary>
  public static readonly TimeSpan IdleTime = TimeSpan.FromSeconds(30);

  private static readonly TimeSpan LoadInterval = TimeSpan.FromSeconds(5);
  private readonly ConcurrentDictionary<Guid, DateTimeOffset> demanded = new();
  private readonly ConcurrentDictionary<Guid, Running> running = new();
  private readonly Dictionary<Guid, DateTimeOffset> lastListener = [];
  private readonly Dictionary<Guid, (int Restarts, string? LastError)> diagnostics = [];
  private readonly SemaphoreSlim wakeUp = new(0);
  private readonly Lock updating = new();
  private readonly ILogger logger = loggerFactory.CreateLogger<LiveChannelManager>();
  private Dictionary<Guid, (LivestreamSettings Settings, string Signature)> livestreams = [];
  private DateTimeOffset nextLoad = DateTimeOffset.MinValue;

  private sealed record Running(LivestreamPublisher Publisher, CancellationTokenSource Stop, Task Task, string Signature);

  public void Demand(Guid id)
  {
    demanded[id] = DateTimeOffset.UtcNow;
    wakeUp.Release();
  }

  /// <summary>
  /// Returns the publisher of a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The running publisher or null.</returns>
  public LivestreamPublisher? Publisher(Guid id) => running.TryGetValue(id, out var entry) ? entry.Publisher : null;

  /// <summary>
  /// Stops at once the publishers of livestreams, which were stopped, removed or changed, so they end before their paths are
  /// removed from MediaMTX instead of failing on the removed path.
  /// </summary>
  public async Task StopChanged()
  {
    List<Guid> changed;
    lock (updating)
    {
      Load(DateTimeOffset.UtcNow);
      changed = [.. running.Where(e => livestreams.GetValueOrDefault(e.Key).Signature != e.Value.Signature).Select(e => e.Key)];
    }

    await Task.WhenAll(changed.Select(StopPublisher)).ConfigureAwait(false);
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    try
    {
      while (!stoppingToken.IsCancellationRequested)
      {
        try
        {
          Update(DateTimeOffset.UtcNow, stoppingToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
          logger.LogWarning("Livestream publishers could not be updated: {Error}.", e.GetType().Name);
        }

        await wakeUp.WaitAsync(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
      }
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
    {
    }
    finally
    {
      foreach (var id in running.Keys.ToList())
      {
        await StopPublisher(id).ConfigureAwait(false);
      }
    }
  }

  /// <summary>
  /// Starts the publishers, which shall run, and stops all others.
  /// </summary>
  /// <param name="now">The current time.</param>
  /// <param name="stoppingToken">Stops all publishers.</param>
  internal void Update(DateTimeOffset now, CancellationToken stoppingToken)
  {
    lock (updating)
    {
      if (now >= nextLoad)
      {
        Load(now);
      }

      Apply(now, stoppingToken);
    }

    Report();
  }

  private void Load(DateTimeOffset now)
  {
    nextLoad = now.Add(LoadInterval);
    livestreams = repository.LoadAll()
      .Where(l => l.Enabled && LivestreamPublisherFactory.HasPublisher(l.SourceType))
      .ToDictionary(l => l.RecordId, l => (l, Signature(l)));
  }

  private void Apply(DateTimeOffset now, CancellationToken stoppingToken)
  {
    foreach (var (id, entry) in running.ToList())
    {
      if (!livestreams.TryGetValue(id, out var livestream) || livestream.Signature != entry.Signature || !ShallRun(livestream.Settings, now))
      {
        _ = StopPublisher(id);
      }
    }

    foreach (var (id, (settings, signature)) in livestreams)
    {
      if (!running.ContainsKey(id) && ShallRun(settings, now))
      {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var publisher = createPublisher?.Invoke(settings)
          ?? new LivestreamPublisher(id, token => factory.Create(settings, token), loggerFactory.CreateLogger<LivestreamPublisher>());
        running[id] = new Running(publisher, stop, Task.Run(() => publisher.Run(stop.Token), CancellationToken.None), signature);
      }
    }
  }

  private void Report()
  {
    foreach (var id in diagnostics.Keys.Where(id => !running.ContainsKey(id)).ToList())
    {
      // a stopped publisher has no failures any more, which the admins see too
      if (diagnostics.Remove(id, out var stopped) && stopped != (0, null))
      {
        notifier.DiagnosticsChanged(id, 0, null);
      }

      reconciler.SetPublisherFailed(id, false);
    }

    foreach (var (id, entry) in running)
    {
      var publisher = entry.Publisher;
      reconciler.SetPublisherFailed(id, publisher.Failed);
      var current = (publisher.RestartsToday, publisher.LastError);
      if (diagnostics.TryGetValue(id, out var previous) && previous == current)
      {
        continue;
      }

      diagnostics[id] = current;
      if (current != (0, null))
      {
        notifier.DiagnosticsChanged(id, current.RestartsToday, current.LastError);
      }
    }
  }

  private bool ShallRun(LivestreamSettings livestream, DateTimeOffset now)
  {
    // MediaMTX rejects a publisher until the path is configured
    if (!reconciler.IsConfigured(LivestreamPaths.Live(livestream.RecordId)))
    {
      return false;
    }

    if (livestream.SourceType == LivestreamSourceType.RtspSrtRtmpPush)
    {
      return reconciler.IsReady(LivestreamPaths.Ingest(livestream.RecordId));
    }

    if (livestream.SourceType != LivestreamSourceType.HttpPull || !livestream.Source.OnDemand)
    {
      return true;
    }

    if (reconciler.IsPlayed(LivestreamPaths.Live(livestream.RecordId)))
    {
      lastListener[livestream.RecordId] = now;
    }

    return (demanded.TryGetValue(livestream.RecordId, out var demandedAt) && now - demandedAt < DemandTime)
      || (lastListener.TryGetValue(livestream.RecordId, out var listenedAt) && now - listenedAt < IdleTime);
  }

  private string Signature(LivestreamSettings livestream) =>
    JsonSerializer.Serialize(new { livestream.SourceType, livestream.Source, livestream.Kind, Secret = repository.LoadProtectedSecret(livestream.RecordId) });

  public override void Dispose()
  {
    wakeUp.Dispose();
    base.Dispose();
    GC.SuppressFinalize(this);
  }

  private async Task StopPublisher(Guid id)
  {
    if (!running.TryRemove(id, out var entry))
    {
      return;
    }

    await entry.Stop.CancelAsync().ConfigureAwait(false);
    try
    {
      await entry.Task.ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
    }
    finally
    {
      entry.Stop.Dispose();
    }
  }
}
