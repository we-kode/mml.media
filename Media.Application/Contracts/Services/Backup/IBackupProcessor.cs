using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Backup;

/// <summary>
/// Writes the files of the backup.
/// </summary>
public interface IBackupProcessor
{
  /// <summary>
  /// Writes new files and the changed metadata of existing ones. Nothing is written, while the backup folder is not available.
  /// </summary>
  /// <param name="now">The current date.</param>
  /// <param name="cancellationToken">Cancels the processing.</param>
  Task ProcessDue(DateTime now, CancellationToken cancellationToken);
}
