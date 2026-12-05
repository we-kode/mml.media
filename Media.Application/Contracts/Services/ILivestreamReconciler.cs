using Media.Application.Models;
using System;

namespace Media.Application.Contracts.Services;

/// <summary>
/// Keeps the paths of MediaMTX in line with the livestreams and provides their current state.
/// </summary>
public interface ILivestreamReconciler
{
  /// <summary>
  /// Applies changed livestreams to MediaMTX right away instead of at the next regular comparison.
  /// </summary>
  void Trigger();

  /// <summary>
  /// Returns the current state of a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The state, which is offline until the first query of MediaMTX.</returns>
  LivestreamStatus Status(Guid id);
}
