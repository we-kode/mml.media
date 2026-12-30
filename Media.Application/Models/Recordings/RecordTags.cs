using Media.Application.Models.Library;

namespace Media.Application.Models.Recordings;

/// <summary>
/// The metadata of a record or of an uploaded file, which are validated.
/// </summary>
/// <param name="Title">The title or null.</param>
/// <param name="Artist">The artist or null.</param>
/// <param name="Album">The album or null.</param>
/// <param name="Genre">The genre or null.</param>
/// <param name="Language">Names or codes of the languages or null.</param>
/// <param name="TrackNumber">The track number or 0.</param>
/// <param name="HasCover">Whether it has a cover.</param>
public record RecordTags(string? Title, string? Artist, string? Album, string? Genre, string? Language, int TrackNumber, bool HasCover);
