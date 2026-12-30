using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;

namespace Media.Application.Contracts.Services.Livestreaming;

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
  /// Returns whether a source sends to a path of MediaMTX.
  /// </summary>
  /// <param name="path">Name of the path.</param>
  /// <returns>True, if the path was ready at the last query of MediaMTX.</returns>
  bool IsReady(string path);

  /// <summary>
  /// Returns whether somebody plays a path of MediaMTX, admins included.
  /// </summary>
  /// <param name="path">Name of the path.</param>
  /// <returns>True, if the path had a listener at the last query of MediaMTX.</returns>
  bool IsPlayed(string path);

  /// <summary>
  /// Returns whether a path is configured in MediaMTX, so a publisher of Media can send to it.
  /// </summary>
  /// <param name="path">Name of the path.</param>
  /// <returns>True, if the path was configured at the last comparison with MediaMTX.</returns>
  bool IsConfigured(string path);

  /// <summary>
  /// Returns the current state of a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The state, which is offline until the first query of MediaMTX.</returns>
  LivestreamStatus Status(Guid id);

  /// <summary>
  /// Returns the current states of all livestreams.
  /// </summary>
  IReadOnlyDictionary<Guid, LivestreamStatus> Statuses { get; }

  /// <summary>
  /// Reports whether the publisher of Media can not use the source of a livestream, which shows the livestream as error.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="failed">Whether the source can not be used.</param>
  void SetPublisherFailed(Guid id, bool failed);
}
