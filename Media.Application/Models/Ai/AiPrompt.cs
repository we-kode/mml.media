using Media.Application.Types.Ai;

namespace Media.Application.Models.Ai;

/// <summary>
/// The prompt a record is prepared with.
/// </summary>
/// <param name="Name">Name of the template or "Custom".</param>
/// <param name="Text">The system prompt.</param>
/// <param name="Mode">How the text is prepared.</param>
public record AiPrompt(string Name, string Text, AiPromptMode Mode);
