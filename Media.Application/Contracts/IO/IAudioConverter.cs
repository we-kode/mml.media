using Media.Application.Models.Recordings;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.IO;

/// <summary>
/// Reads audio files of all supported formats and converts them to MP3.
/// </summary>
public interface IAudioConverter
{
  /// <summary>
  /// Reads the first audio stream and the tags of a file.
  /// </summary>
  /// <param name="path">Path of the file.</param>
  /// <param name="cancellationToken">Cancels the reading.</param>
  /// <returns>The audio or null, if the file has no audio or an unsupported format.</returns>
  Task<AudioProbe?> Probe(string path, CancellationToken cancellationToken);

  /// <summary>
  /// Writes the first audio stream of a file as MP3 file without tags and pictures.
  /// </summary>
  /// <param name="inputPath">Path of the file.</param>
  /// <param name="outputPath">Path of the MP3 file, which is replaced.</param>
  /// <param name="bitrate">The bitrate in kbit/s.</param>
  /// <param name="cancellationToken">Cancels the conversion.</param>
  Task ToMp3(string inputPath, string outputPath, int bitrate, CancellationToken cancellationToken);
}
