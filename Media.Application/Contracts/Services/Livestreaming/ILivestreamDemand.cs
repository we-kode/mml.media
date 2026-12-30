using System;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Receives listeners of livestreams, whose source is only connected while somebody listens.
/// </summary>
public interface ILivestreamDemand
{
  /// <summary>
  /// Connects the source of a livestream, because a listener was admitted.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  void Demand(Guid id);
}
