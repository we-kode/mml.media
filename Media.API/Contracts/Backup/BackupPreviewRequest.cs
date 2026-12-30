using Media.Application.Models.Backup;

namespace Media.API.Contracts.Backup;

/// <summary>
/// Request for the path of a record in the backup.
/// </summary>
/// <param name="Values">The values of the record.</param>
/// <param name="Rule">The rule or null for the saved one.</param>
public record BackupPreviewRequest(BackupValues Values, BackupRule? Rule = null);
