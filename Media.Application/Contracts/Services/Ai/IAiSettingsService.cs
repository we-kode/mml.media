using Media.Application.Models.Ai;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Reads the settings of the AI processing.
/// </summary>
public interface IAiSettingsService
{
  /// <summary>
  /// Returns the current settings with decrypted API keys.
  /// </summary>
  AiConfiguration Current();

  /// <summary>
  /// Returns the availability of the AI features.
  /// </summary>
  AiStatus Status();
}
