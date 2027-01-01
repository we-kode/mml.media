namespace Media.Application.Types.Ai;

/// <summary>
/// What the title of a record is created from.
/// </summary>
public enum AiTitleMode
{
  /// <summary>
  /// The chat model names the topic of the whole content, e.g. of a speech.
  /// </summary>
  Content = 0,

  /// <summary>
  /// The title is the beginning of the text, e.g. the first line of a song or poem.
  /// </summary>
  Beginning = 1,
}
