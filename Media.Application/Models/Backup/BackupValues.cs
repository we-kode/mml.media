using Media.Application.Models.Library;
using System;

namespace Media.Application.Models.Backup;

/// <summary>
/// Values of a record, which are used in folder and file names of the backup.
/// </summary>
/// <param name="Date">Day of the record.</param>
/// <param name="TrackNumber">Track number or 0.</param>
/// <param name="Session">Number of the session or null.</param>
/// <param name="SessionName">Name of the session or null.</param>
/// <param name="Genre">Genre or null.</param>
/// <param name="Title">Title or null.</param>
/// <param name="Artist">Artist or null.</param>
/// <param name="Album">Album or null.</param>
/// <param name="Language">Language or null.</param>
/// <param name="FileName">Name of the uploaded file without extension or null.</param>
public record BackupValues(
  DateOnly Date,
  int TrackNumber = 0,
  int? Session = null,
  string? SessionName = null,
  string? Genre = null,
  string? Title = null,
  string? Artist = null,
  string? Album = null,
  string? Language = null,
  string? FileName = null);
