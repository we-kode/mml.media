using System;

namespace Media.Application.Models.Backup;

/// <summary>
/// File in the backup folder.
/// </summary>
/// <param name="Size">Size in bytes.</param>
/// <param name="ModifiedAt">Date of the last change in UTC.</param>
public record BackupFile(long Size, DateTime ModifiedAt);
