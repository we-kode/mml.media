using System;

namespace Media.Application.Models.Recordings;

/// <summary>
/// Missing tags of a file, which are added after its upload.
/// </summary>
/// <param name="Cover">Whether a cover of the cover library is the default.</param>
/// <param name="Title">Whether the AI creates a title.</param>
/// <param name="CoverId">Id of the default cover or null.</param>
/// <param name="CoverFileName">File name of the default cover or null.</param>
public record UploadDefaults(bool Cover, bool Title, Guid? CoverId = null, string? CoverFileName = null);
