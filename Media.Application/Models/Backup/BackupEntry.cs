namespace Media.Application.Models.Backup;

/// <summary>
/// Folder or MP3 file of the backup folder.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
/// <param name="Size">Size of a file in bytes.</param>
/// <param name="IsLinked">Whether a file is linked to a record.</param>
public record BackupEntry(string Name, bool IsFolder, long Size = 0, bool IsLinked = false);
