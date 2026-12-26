using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.IO;

/// <summary>
/// Splits audio files into small segments for the transcription.
/// </summary>
public interface IAudioSegmenter
{
  /// <summary>
  /// Splits the audio into mono segments of at most ten minutes, cut at silences where possible. Segments not cut at a silence overlap the previous one by a few seconds.
  /// </summary>
  /// <param name="inputPath">Path of the audio file.</param>
  /// <param name="folder">The empty folder the segments are written to.</param>
  /// <param name="cancellationToken">Cancels the splitting.</param>
  /// <returns>The paths of the segments in their order, the second each starts at in the audio and whether each overlaps the previous one.</returns>
  Task<IList<(string Path, double Start, bool Overlaps)>> Split(string inputPath, string folder, CancellationToken cancellationToken);
}
