using Media.Application.Models;
using System.Collections.Generic;

namespace Media.Application.Contracts.IO;

/// <summary>
/// Lists the sound card inputs of the server.
/// </summary>
public interface IAudioDevices
{
  /// <summary>
  /// Loads the sound card devices, which can record.
  /// </summary>
  /// <returns>The devices or an empty list, if the server has no sound card or none is passed into the container.</returns>
  IList<AudioDevice> List();
}
