using Media.Application.Models.Recordings;
using System.Collections.Generic;

namespace Media.Application.Contracts.Services.Recordings;

/// <summary>
/// Validates metadata of records with the rules of the setting for uploads.
/// </summary>
public interface IRecordValidator
{
  /// <summary>
  /// Validates the metadata of a record.
  /// </summary>
  /// <param name="tags">The metadata.</param>
  /// <returns>The error codes by the names of the invalid fields, empty if all are valid.</returns>
  IDictionary<string, string> Validate(RecordTags tags);

  /// <summary>
  /// Validates the name and the tags of an uploaded file. Missing tags, which are added after the upload, are valid.
  /// </summary>
  /// <param name="path">Path of the file.</param>
  /// <param name="probe">The audio of the file or null for MP3 files.</param>
  /// <returns>The first error code or null, if the file is valid.</returns>
  string? ValidateFile(string path, AudioProbe? probe);

  /// <summary>
  /// Validates metadata entered for an uploaded file. Missing metadata, which are added after the upload, are valid.
  /// </summary>
  /// <param name="tags">The metadata.</param>
  /// <returns>The first error code or null, if the metadata are valid.</returns>
  string? ValidateUpload(RecordTags tags);

  /// <summary>
  /// Returns which missing tags of a file are added after its upload.
  /// </summary>
  /// <param name="genre">Genre of the file or null.</param>
  /// <param name="artist">Artist of the file or null.</param>
  /// <param name="album">Album of the file or null.</param>
  UploadDefaults Defaults(string? genre, string? artist, string? album);
}
