using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.IO;

/// <summary>
/// Splits audio files into small parts for the transcription.
/// </summary>
public interface IAudioSegmenter
{
  /// <summary>
  /// Splits the audio into mono parts of at most half a minute, cut at the quietest moment, so singing and speech are rarely cut within a word.
  /// </summary>
  /// <param name="inputPath">Path of the audio file.</param>
  /// <param name="folder">The folder the parts are written to.</param>
  /// <param name="cancellationToken">Cancels the splitting.</param>
  /// <returns>The paths of the parts in their order and the seconds each starts and ends at in the audio.</returns>
  Task<IList<(string Path, double Start, double End)>> Split(string inputPath, string folder, CancellationToken cancellationToken);

  /// <summary>
  /// Writes a part of the audio as mono file.
  /// </summary>
  /// <param name="inputPath">Path of the audio file.</param>
  /// <param name="folder">The folder the part is written to.</param>
  /// <param name="start">The second the part starts at.</param>
  /// <param name="seconds">The maximum length of the part in seconds.</param>
  /// <param name="cancellationToken">Cancels the cutting.</param>
  /// <returns>The path of the part.</returns>
  Task<string> Cut(string inputPath, string folder, double start, double seconds, CancellationToken cancellationToken);
}
