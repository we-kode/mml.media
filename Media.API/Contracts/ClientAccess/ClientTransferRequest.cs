namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// Request to copy the data of one client to another client, e.g. when a device is replaced.
/// </summary>
public class ClientTransferRequest
{
  /// <summary>
  /// Id of the client, whose data is copied.
  /// </summary>
  public string SourceClientId { get; set; } = string.Empty;

  /// <summary>
  /// Id of the client, who receives the data.
  /// </summary>
  public string TargetClientId { get; set; } = string.Empty;

  /// <summary>
  /// Whether two different clients are given.
  /// </summary>
  public bool IsValid() => !string.IsNullOrWhiteSpace(SourceClientId) && !string.IsNullOrWhiteSpace(TargetClientId) && SourceClientId != TargetClientId;
}
