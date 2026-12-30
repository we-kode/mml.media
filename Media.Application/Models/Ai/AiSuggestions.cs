using Media.Application.Models.Library;

namespace Media.Application.Models.Ai;

/// <summary>
/// The values the AI can suggest for a record with the current settings.
/// </summary>
/// <param name="Title">Whether a title can be suggested.</param>
/// <param name="Language">Whether the languages can be detected.</param>
public record AiSuggestions(bool Title, bool Language);
