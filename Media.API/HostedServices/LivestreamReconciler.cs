using Media.API.Services.Livestreaming;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

/// <summary>
/// Creates, changes and removes the paths of MediaMTX according to the livestreams and queries their state every second.
/// Credentials of sources are decrypted only to configure MediaMTX and are never stored outside the database. After a restart of MediaMTX
/// the paths are created again at the next comparison. With every query changed states are sent and listeners kicked, who may not listen any more.
/// </summary>
public class LivestreamReconciler(
  ILivestreamRepository repository,
  IMediaMtxClient client,
  ILivestreamSecretProtector protector,
  LivestreamSourceValidator validator,
  MediaMtxOptions options,
  ILivestreamNotifier notifier,
  LivestreamSessions sessions,
  ILogger<LivestreamReconciler> logger,
  TimeProvider? timeProvider = null) : BackgroundService, ILivestreamReconciler
{
  /// <summary>
  /// Time a started livestream is connecting and a lost source is reported as lost, before the livestream is offline.
  /// </summary>
  public static readonly TimeSpan StateGrace = TimeSpan.FromSeconds(30);

  private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
  private readonly ConcurrentDictionary<Guid, bool> publisherFailures = new();
  private readonly Dictionary<Guid, Transition> transitions = [];
  private readonly SemaphoreSlim wakeUp = new(0);
  private readonly ConcurrentDictionary<Guid, LivestreamStatus> statuses = new();
  private readonly Dictionary<string, string> applied = [];
  private readonly HashSet<Guid> failed = [];
  private IList<LivestreamSettings> livestreams = [];
  private DateTimeOffset nextReconcile = DateTimeOffset.MinValue;
  private volatile bool triggered;
  private volatile HashSet<string> readyPaths = [];
  private volatile HashSet<string> playedPaths = [];
  private volatile HashSet<string> configuredPaths = [];
  private bool reachable = true;

  private sealed class Transition(DateTimeOffset started)
  {
    public DateTimeOffset Started { get; } = started;

    public DateTimeOffset? LostAt { get; set; }

    public bool WasOnline { get; set; }
  }

  public IReadOnlyDictionary<Guid, LivestreamStatus> Statuses => statuses;

  public void SetPublisherFailed(Guid id, bool failed)
  {
    if (failed)
    {
      publisherFailures[id] = true;
    }
    else
    {
      publisherFailures.TryRemove(id, out _);
    }
  }

  public void Trigger()
  {
    triggered = true;
    wakeUp.Release();
  }

  public bool IsReady(string path) => readyPaths.Contains(path);

  public bool IsPlayed(string path) => playedPaths.Contains(path);

  public bool IsConfigured(string path) => configuredPaths.Contains(path);

  public override void Dispose()
  {
    wakeUp.Dispose();
    base.Dispose();
    GC.SuppressFinalize(this);
  }

  public LivestreamStatus Status(Guid id) => statuses.GetValueOrDefault(id, new LivestreamStatus(LivestreamState.Offline, 0, 0));

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    while (!stoppingToken.IsCancellationRequested)
    {
      var active = false;
      try
      {
        var forced = triggered;
        if (forced || DateTimeOffset.UtcNow >= nextReconcile)
        {
          triggered = false;
          nextReconcile = DateTimeOffset.UtcNow.AddSeconds(options.ReconcileIntervalSeconds);
          await Reconcile(forced, stoppingToken).ConfigureAwait(false);
        }

        // without started livestreams MediaMTX is not queried at all, it may even not be deployed
        active = livestreams.Any(l => l.Enabled);
        var paths = active ? await client.ListPaths(stoppingToken).ConfigureAwait(false) : [];
        if (applied.Keys.Except(paths.Select(p => p.Name)).Any())
        {
          // MediaMTX lost configured paths, e.g. after a restart
          applied.Clear();
          triggered = true;
        }

        configuredPaths = [.. applied.Keys];

        readyPaths = [.. paths.Where(p => p.Ready).Select(p => p.Name)];
        playedPaths = [.. paths.Where(p => p.Readers.Any(r => r.IsListener)).Select(p => p.Name)];
        UpdateStatuses(paths, time.GetUtcNow());
        await CheckSessions(paths, stoppingToken).ConfigureAwait(false);
        if (!reachable && active)
        {
          reachable = true;
          logger.LogInformation("MediaMTX is reachable again.");
        }
      }
      catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
      {
        active = livestreams.Any(l => l.Enabled);
        if (reachable && active)
        {
          reachable = false;
          logger.LogWarning("MediaMTX is not reachable: {Error}. Livestreams are offline until it is reachable again.", e.GetType().Name);
        }

        applied.Clear();
        configuredPaths = [];
        readyPaths = [];
        playedPaths = [];
        nextReconcile = active ? DateTimeOffset.MinValue : nextReconcile;
        UpdateStatuses([], time.GetUtcNow());
      }

      var wait = active ? TimeSpan.FromSeconds(options.StatusIntervalSeconds) : TimeSpan.FromSeconds(options.ReconcileIntervalSeconds);
      await wakeUp.WaitAsync(wait, stoppingToken).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Compares the livestreams with the paths of MediaMTX and applies the differences.
  /// </summary>
  /// <param name="forced">Compares even if no livestream is started, e.g. to remove the path of a stopped livestream.</param>
  /// <param name="cancellationToken">Cancels the comparison.</param>
  public async Task Reconcile(bool forced = true, CancellationToken cancellationToken = default)
  {
    livestreams = repository.LoadAll();
    if (!forced && applied.Count == 0 && !livestreams.Any(l => l.Enabled))
    {
      failed.Clear();
      return;
    }

    var configured = (await client.ListConfiguredPaths(cancellationToken).ConfigureAwait(false))
      .Where(name => name.StartsWith(LivestreamPaths.LivePrefix, StringComparison.Ordinal) || name.StartsWith(LivestreamPaths.IngestPrefix, StringComparison.Ordinal))
      .ToHashSet();
    var desired = new HashSet<string>();
    failed.Clear();
    foreach (var livestream in livestreams.Where(l => l.Enabled))
    {
      var configuration = await BuildPath(livestream, cancellationToken).ConfigureAwait(false);
      if (configuration == null)
      {
        failed.Add(livestream.RecordId);
        continue;
      }

      var paths = new List<(string Path, JsonObject Configuration)> { (LivestreamPaths.Live(livestream.RecordId), configuration) };
      if (livestream.SourceType == LivestreamSourceType.RtspSrtRtmpPush)
      {
        paths.Add((LivestreamPaths.Ingest(livestream.RecordId), new JsonObject { ["source"] = "publisher" }));
      }

      foreach (var (path, pathConfiguration) in paths)
      {
        if (!await Apply(path, pathConfiguration, configured, cancellationToken).ConfigureAwait(false))
        {
          failed.Add(livestream.RecordId);
          logger.LogWarning("MediaMTX rejected the source of livestream {Id}.", livestream.RecordId);
          break;
        }

        desired.Add(path);
      }
    }

    foreach (var path in configured.Where(path => !desired.Contains(path)))
    {
      await client.DeletePath(path, cancellationToken).ConfigureAwait(false);
      applied.Remove(path);
    }
  }

  private async Task<bool> Apply(string path, JsonObject configuration, HashSet<string> configured, CancellationToken cancellationToken)
  {
    // only a hash of the configuration is kept, because it contains the decrypted credentials of the source
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(configuration.ToJsonString())));
    if (configured.Contains(path) && applied.GetValueOrDefault(path) == hash)
    {
      return true;
    }

    try
    {
      // after a restart of Media the paths of MediaMTX are kept, replacing an unchanged one would disconnect its publisher and listeners
      if (configured.Contains(path) && !applied.ContainsKey(path)
        && await client.GetPath(path, cancellationToken).ConfigureAwait(false) is { } current
        && configuration.All(entry => JsonNode.DeepEquals(entry.Value, current[entry.Key])))
      {
        applied[path] = hash;
        return true;
      }

      await client.SetPath(path, configuration, cancellationToken).ConfigureAwait(false);
      applied[path] = hash;
      return true;
    }
    catch (HttpRequestException e) when (e.StatusCode is { } status && (int)status is >= 400 and < 500)
    {
      // the path is removed afterwards, so a stopped or changed source is never played with an old configuration
      return false;
    }
  }

  /// <summary>
  /// Builds the configuration of the path of a livestream. Hosts of pulled sources are checked again and, if possible, replaced by the checked address.
  /// </summary>
  /// <param name="livestream">The livestream.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>The configuration or null, if the source can not be used.</returns>
  internal async Task<JsonObject?> BuildPath(LivestreamSettings livestream, CancellationToken cancellationToken = default)
  {
    var type = livestream.SourceType;
    if (!type.IsPull() || type == LivestreamSourceType.HttpPull)
    {
      return new JsonObject { ["source"] = "publisher" };
    }

    var secret = new LivestreamSecret();
    var protectedSecret = livestream.HasSecret ? repository.LoadProtectedSecret(livestream.RecordId) : null;
    if (protectedSecret != null)
    {
      if (protector.Unprotect(protectedSecret) is not { } decrypted)
      {
        logger.LogWarning("The credentials of livestream {Id} can not be decrypted. Enter them again.", livestream.RecordId);
        return null;
      }

      secret = decrypted;
    }

    var url = type == LivestreamSourceType.ChannelServer
      ? $"{livestream.Source.Url?.TrimEnd('/')}/whep/{Uri.EscapeDataString(livestream.Source.Channel ?? string.Empty)}"
      : livestream.Source.Url;
    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
    {
      return null;
    }

    var tls = uri.Scheme is "https" or "rtsps";
    var address = await validator.ResolveAllowed(uri.IdnHost, cancellationToken).ConfigureAwait(false);
    if (address == null)
    {
      logger.LogWarning("The source of livestream {Id} is not reachable or not allowed.", livestream.RecordId);
      return null;
    }

    var builder = new UriBuilder(uri);
    if (!tls)
    {
      builder.Host = address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
    }

    var configuration = new JsonObject { ["sourceOnDemand"] = livestream.Source.OnDemand };
    builder.Query = JoinQuery(builder.Query, secret.Query);
    if (type == LivestreamSourceType.RtspSrtPull)
    {
      if (uri.Scheme == "srt")
      {
        builder.Query = JoinQuery(builder.Query, secret.Password == null ? null : $"passphrase={Uri.EscapeDataString(secret.Password)}");
      }
      else
      {
        builder.UserName = Uri.EscapeDataString(secret.Username ?? string.Empty);
        builder.Password = Uri.EscapeDataString(secret.Password ?? string.Empty);
        configuration["rtspTransport"] = "tcp";
      }

      if (livestream.Source.QueryName != null && secret.Token != null)
      {
        builder.Query = JoinQuery(builder.Query, $"{Uri.EscapeDataString(livestream.Source.QueryName)}={Uri.EscapeDataString(secret.Token)}");
      }
    }
    else
    {
      builder.Scheme = tls ? "wheps" : "whep";
      if (!string.IsNullOrEmpty(secret.Token))
      {
        configuration["whepBearerToken"] = secret.Token;
      }
    }

    configuration["source"] = builder.Uri.AbsoluteUri;
    return configuration;
  }

  /// <summary>
  /// Derives the states of the livestreams from the paths of MediaMTX and sends the changes.
  /// </summary>
  /// <param name="paths">The paths of MediaMTX.</param>
  /// <param name="now">The current time.</param>
  internal void UpdateStatuses(IList<MediaMtxPath> paths, DateTimeOffset now)
  {
    var byName = paths.ToDictionary(p => p.Name);
    foreach (var livestream in livestreams)
    {
      var id = livestream.RecordId;
      var path = byName.GetValueOrDefault(LivestreamPaths.Live(id));
      var (listeners, fallbackListeners) = sessions.CountClients(path?.Readers ?? []);
      var status = new LivestreamStatus(State(livestream, path?.Ready == true, now), listeners, fallbackListeners);
      var previous = statuses.GetValueOrDefault(id);
      statuses[id] = status;
      if (previous != status)
      {
        notifier.StatusChanged(id, livestream.Groups.Select(g => g.Id), previous, status);
      }
    }

    foreach (var removed in statuses.Keys.Except(livestreams.Select(l => l.RecordId)))
    {
      statuses.TryRemove(removed, out _);
      transitions.Remove(removed);
    }
  }

  private LivestreamState State(LivestreamSettings livestream, bool ready, DateTimeOffset now)
  {
    var id = livestream.RecordId;
    if (!livestream.Enabled)
    {
      transitions.Remove(id);
      return LivestreamState.Stopped;
    }

    if (!transitions.TryGetValue(id, out var transition))
    {
      transition = new Transition(now);
      transitions[id] = transition;
    }

    if (failed.Contains(id) || publisherFailures.ContainsKey(id))
    {
      return LivestreamState.Error;
    }

    if (ready)
    {
      transition.WasOnline = true;
      transition.LostAt = null;
      return LivestreamState.Online;
    }

    if (!reachable)
    {
      return LivestreamState.Offline;
    }

    if (livestream.SourceType.IsPull() && livestream.Source.OnDemand)
    {
      return LivestreamState.Standby;
    }

    if (transition.WasOnline)
    {
      transition.LostAt ??= now;
      return now - transition.LostAt < StateGrace ? LivestreamState.SourceLost : LivestreamState.Offline;
    }

    return now - transition.Started < StateGrace ? LivestreamState.Connecting : LivestreamState.Offline;
  }

  private async Task CheckSessions(IList<MediaMtxPath> paths, CancellationToken cancellationToken)
  {
    var kick = sessions.Check(time.GetUtcNow(), paths.SelectMany(p => p.Readers), livestreams.ToDictionary(l => l.RecordId));
    foreach (var reader in kick)
    {
      try
      {
        await client.Kick(reader.Type, reader.Id, cancellationToken).ConfigureAwait(false);
        if (logger.IsEnabled(LogLevel.Information))
        {
          logger.LogInformation("Listening session {Id} was ended, because its client may not listen any more.", reader.Id);
        }
      }
      catch (HttpRequestException e)
      {
        if (logger.IsEnabled(LogLevel.Warning))
        {
          logger.LogWarning("Listening session {Id} could not be ended: {Error}.", reader.Id, e.Message);
        }
      }
    }
  }

  private static string JoinQuery(string query, string? parameter) =>
    string.IsNullOrEmpty(parameter) ? query.TrimStart('?') : string.Join('&', new[] { query.TrimStart('?'), parameter }.Where(p => p.Length > 0));
}
