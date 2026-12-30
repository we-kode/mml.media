namespace Media.Application.Types.Ai;

/// <summary>
/// Steps of the AI processing of a record in their order.
/// </summary>
public enum AiJobStep
{
  /// <summary>
  /// The audio is transcribed.
  /// </summary>
  Transcribe = 0,

  /// <summary>
  /// The transcript is prepared with the prompt of the genre.
  /// </summary>
  Prepare = 1,

  /// <summary>
  /// A title is generated.
  /// </summary>
  Title = 2,

  /// <summary>
  /// The embeddings for the semantic search are computed.
  /// </summary>
  Embed = 3,
}
