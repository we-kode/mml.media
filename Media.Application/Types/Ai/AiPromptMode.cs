namespace Media.Application.Types.Ai;

/// <summary>
/// How a transcript is prepared with a prompt.
/// </summary>
public enum AiPromptMode
{
  /// <summary>
  /// The whole text is kept and formatted, e.g. lyrics by verses and chorus.
  /// </summary>
  Format = 0,

  /// <summary>
  /// The text is condensed into one summary, e.g. of a speech.
  /// </summary>
  Summarize = 1,
}
