namespace Media.Application.Models;

/// <summary>
/// Missing tags of a file, which are added after its upload.
/// </summary>
/// <param name="Cover">Whether a cover of the cover library is the default.</param>
/// <param name="Title">Whether the AI creates a title.</param>
public record UploadDefaults(bool Cover, bool Title);
