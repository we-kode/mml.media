using System;

namespace Media.Application.Models.Backup;

/// <summary>
/// Number of records, whose backup is not complete.
/// </summary>
/// <param name="Waiting">Number of records waiting for the backup.</param>
/// <param name="Problems">Number of records, whose backup needs attention.</param>
/// <param name="WaitingSince">Date, since when a new record waits for its first backup, or null.</param>
public record BackupCounts(int Waiting, int Problems, DateTime? WaitingSince);
