namespace Media.API.Contracts.Backup;

/// <summary>
/// Path of a record in the backup.
/// </summary>
/// <param name="Path">The path within the backup folder.</param>
/// <param name="HasSimilarNames">Whether the records of a day easily get the same file name.</param>
public record BackupPreviewResponse(string Path, bool HasSimilarNames);
