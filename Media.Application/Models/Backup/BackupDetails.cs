namespace Media.Application.Models.Backup;

/// <summary>
/// Backup of a record.
/// </summary>
/// <param name="Link">The link to the file or null, if the record is not backed up.</param>
/// <param name="RulePath">Path of the file according to the current rule and metadata.</param>
/// <param name="MatchesRule">Whether the linked file has the path of the rule.</param>
public record BackupDetails(BackupLink? Link, string RulePath, bool MatchesRule);
