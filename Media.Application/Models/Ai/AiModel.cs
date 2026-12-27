namespace Media.Application.Models.Ai;

/// <summary>
/// A model offered by an OpenAI compatible API.
/// </summary>
/// <param name="Id">The name of the model.</param>
/// <param name="Task">What the model is used for or null if the API does not state it.</param>
public record AiModel(string Id, string? Task);
