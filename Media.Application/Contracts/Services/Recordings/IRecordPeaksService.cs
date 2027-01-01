using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Recordings;

/// <summary>
/// Measures and stores the loudness peaks of records, from which the apps draw their waveforms.
/// </summary>
public interface IRecordPeaksService
{
  /// <summary>
  /// Returns the stored peaks of the record and measures them first, if they are missing. A record, whose measuring failed, is not
  /// measured again for a while.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <param name="cancellationToken">Cancels the measuring.</param>
  /// <returns>The peaks, empty if they could not be measured.</returns>
  Task<byte[]> Get(Guid id, CancellationToken cancellationToken);

  /// <summary>
  /// Measures and stores the peaks of the record. A failed measuring is logged and leaves the peaks missing; measured peaks, which could
  /// not be stored, are returned anyway.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <param name="cancellationToken">Cancels the measuring.</param>
  /// <returns>The peaks, empty if they could not be measured.</returns>
  Task<byte[]> Measure(Guid id, CancellationToken cancellationToken);
}
