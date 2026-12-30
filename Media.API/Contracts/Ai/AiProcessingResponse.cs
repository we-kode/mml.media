namespace Media.API.Contracts.Ai;

/// <summary>
/// Whether a record is processed by the AI.
/// </summary>
public class AiProcessingResponse
{
  /// <summary>Whether the record is processed or waits for its processing. False if the processing failed finally.</summary>
  public bool Processing { get; set; }
}
