using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.IO;

/// <summary>
/// Measures the loudness of audio files for waveforms.
/// </summary>
public interface IAudioPeaks
{
  /// <summary>
  /// Returns the highest loudness of each of <paramref name="count"/> equally long parts of the audio, scaled to the loudest part (255).
  /// </summary>
  /// <param name="path">Path of the audio file.</param>
  /// <param name="duration">Duration of the audio.</param>
  /// <param name="count">Number of parts.</param>
  /// <param name="cancellationToken">Cancels the measuring.</param>
  /// <returns>The loudness of the parts, all 0 for a silent audio.</returns>
  Task<byte[]> Compute(string path, TimeSpan duration, int count, CancellationToken cancellationToken);
}
