using Media.Application.Models.Backup;
using System;
using System.IO;

namespace Media.Application.Models.Recordings;

/// <summary>
/// An uploaded file.
/// </summary>
/// <param name="Name">Name of the file as sent by the client.</param>
/// <param name="Content">The seekable content.</param>
/// <param name="ModifiedAt">Last modification date of the file.</param>
/// <param name="Backup">Requests the backup of the record or null.</param>
public record UploadFile(string Name, Stream Content, DateTime ModifiedAt, UploadBackup? Backup = null);
