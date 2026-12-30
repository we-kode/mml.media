using Media.API.Sockets;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Sends the states, listeners, diagnostics and loudness of livestreams over the <see cref="LivestreamHub"/>. Clients never receive listener numbers or diagnostics.
/// The loudness of a livestream is skipped, while its previous value is still sent, so slow connections do not build up a backlog.
/// </summary>
public sealed class LivestreamNotifier : ILivestreamNotifier, IDisposable
{
  private readonly IHubContext<LivestreamHub> hub;
  private readonly LivestreamSessions sessions;
  private readonly LivestreamLevelReader levels;
  private readonly ILogger<LivestreamNotifier> logger;
  private readonly ConcurrentDictionary<Guid, bool> sendingLevels = new();

  /// <summary>
  /// Creates the notifier and sends the loudness read by the level reader.
  /// </summary>
  /// <param name="hub">The livestream hub.</param>
  /// <param name="sessions">The connections of admins and clients.</param>
  /// <param name="levels">The reader of the loudness.</param>
  /// <param name="logger">The logger.</param>
  public LivestreamNotifier(IHubContext<LivestreamHub> hub, LivestreamSessions sessions, LivestreamLevelReader levels, ILogger<LivestreamNotifier> logger)
  {
    this.hub = hub;
    this.sessions = sessions;
    this.levels = levels;
    this.logger = logger;
    levels.Updated += LevelUpdated;
  }

  public void StatusChanged(Guid id, IEnumerable<Guid> groups, LivestreamStatus? previous, LivestreamStatus current)
  {
    if (previous?.State != current.State)
    {
      Send(sessions.Recipients(groups), LivestreamEvents.StatusChanged, new { id, state = current.State });
    }

    if (previous?.Listeners != current.Listeners || previous.FallbackListeners != current.FallbackListeners)
    {
      Send(sessions.Recipients([], true), LivestreamEvents.ListenersChanged, new { id, listeners = current.Listeners, fallbackListeners = current.FallbackListeners });
    }
  }

  public void DiagnosticsChanged(Guid id, int restarts, string? lastError) =>
    Send(sessions.Recipients([], true), LivestreamEvents.DiagnosticsChanged, new { id, restarts, lastError });

  public void Dispose() => levels.Updated -= LevelUpdated;

  private void LevelUpdated(Guid id, LivestreamLevel level)
  {
    if (!sendingLevels.TryAdd(id, true))
    {
      return;
    }

    _ = SendLevel(id, level);
  }

  private async Task SendLevel(Guid id, LivestreamLevel level)
  {
    try
    {
      await hub.Clients.Group(LivestreamHub.LevelGroup(id)).SendAsync(LivestreamEvents.Levels, new { id, level = level.Level, bands = level.Bands }).ConfigureAwait(false);
    }
    catch (Exception e)
    {
      if (logger.IsEnabled(LogLevel.Debug))
      {
        logger.LogDebug("The loudness of livestream {Id} could not be sent: {Error}.", id, e.GetType().Name);
      }
    }
    finally
    {
      sendingLevels.TryRemove(id, out _);
    }
  }

  private void Send(IReadOnlyList<string> connections, string method, object message)
  {
    if (connections.Count > 0)
    {
      _ = hub.Clients.Clients(connections).SendAsync(method, message).ContinueWith(
        task =>
        {
          if (logger.IsEnabled(LogLevel.Debug))
          {
            logger.LogDebug("Livestream event {Event} could not be sent: {Error}.", method, task.Exception?.InnerException?.GetType().Name);
          }
        },
        TaskContinuationOptions.OnlyOnFaulted);
    }
  }
}
