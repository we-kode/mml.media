using Media.Application.Models;
using System.Collections.Generic;

namespace Media.Application.Contracts.Repositories;

public interface ISettingRepository
{

  /// <summary>
  /// Returns saved value of given key.
  /// </summary>
  /// <param name="key">key of the setting to be loaded.</param>
  /// <param name="defaultValue">Default Value if setting not exists.</param>
  /// <returns>Saved value as <see cref="string"/>.</returns>
  string Get(string key, string defaultValue);

  /// <summary>
  /// Saves the given settings.
  /// </summary>
  /// <param name="key">Key to be saved.</param>
  /// <param name="value">Value to be saved.</param>
  void Save(string key, string value);

  /// <summary>
  /// Returns the saved settings.
  /// </summary>
  /// <returns><see cref="Settings"></see></returns>
  Settings Get();

  /// <summary>
  /// Saves settings.
  /// </summary>
  /// <param name="settings">Map of settings to be saved.</param>
  void Save(Settings settings);

  /// <summary>
  /// Returns all settings whose key starts with the prefix.
  /// </summary>
  /// <param name="prefix">The prefix of the keys.</param>
  IDictionary<string, string> GetByPrefix(string prefix);
}
