namespace Media.Application.Types.Ai;

/// <summary>
/// How the reasoning of the chat model is configured in requests.
/// </summary>
public enum AiReasoningMode
{
  /// <summary>
  /// No reasoning parameter is sent, the default of the model applies.
  /// </summary>
  Default = 0,

  /// <summary>
  /// The reasoning effort level is sent.
  /// </summary>
  Effort = 1,

  /// <summary>
  /// Thinking is switched on or off, for models which only support a switch.
  /// </summary>
  Toggle = 2,
}
