using Media.Application.Types.Backup;

namespace Media.Application.Models.Backup;

/// <summary>
/// The backup folder.
/// </summary>
/// <param name="State">State of the folder.</param>
/// <param name="TotalBytes">Size of the storage in bytes or null if it is unknown.</param>
/// <param name="FreeBytes">Free space in bytes or null if it is unknown.</param>
public record BackupTargetStatus(BackupTargetState State, long? TotalBytes = null, long? FreeBytes = null);
