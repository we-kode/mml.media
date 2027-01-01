using Media.Application.Models.Livestreaming;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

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

  /// <summary>
  /// Loads the sources of the PulseAudio or PipeWire server passed into the container, e.g. the monitors of virtual sound cards.
  /// </summary>
  /// <param name="cancellationToken">Cancels the loading.</param>
  /// <returns>The sources or an empty list, if no sound server is reachable.</returns>
  Task<IList<AudioDevice>> ListVirtual(CancellationToken cancellationToken = default);
}
