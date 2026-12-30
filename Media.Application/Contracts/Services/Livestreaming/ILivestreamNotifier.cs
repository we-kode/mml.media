using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Sends changes of livestreams to the connected admins and clients.
/// </summary>
public interface ILivestreamNotifier
{
  /// <summary>
  /// Sends a changed state to admins and to clients in the groups of the livestream, changed listener numbers only to admins.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="groups">Groups of the livestream.</param>
  /// <param name="previous">The status before, null if unknown.</param>
  /// <param name="current">The current status.</param>
  void StatusChanged(Guid id, IEnumerable<Guid> groups, LivestreamStatus? previous, LivestreamStatus current);

  /// <summary>
  /// Sends changed restarts or a changed last error of the source connected by Media to admins.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="restarts">Restarts in the last 24 hours.</param>
  /// <param name="lastError">Last error without credentials.</param>
  void DiagnosticsChanged(Guid id, int restarts, string? lastError);
}
