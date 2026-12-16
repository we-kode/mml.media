namespace Media.Application.Contracts.Services;

/// <summary>
/// Wakes the processing of the AI jobs, when jobs were added or became due.
/// </summary>
public interface IAiJobNotifier
{
  /// <summary>
  /// Reports that jobs were added or became due.
  /// </summary>
  void JobsChanged();
}
