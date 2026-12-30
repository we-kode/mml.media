namespace Media.API.Contracts.Backup;

/// <summary>
/// Request to back a record up to a file.
/// </summary>
/// <param name="Path">Path of the file within the backup folder.</param>
/// <param name="Existing">Whether the file exists already.</param>
public record BackupLinkRequest(string Path, bool Existing = false);
