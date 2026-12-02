namespace Media.API.Contracts;

/// <summary>
/// Request to copy the favorites of one client to another client.
/// </summary>
public class FavoriteTransferRequest
{
  /// <summary>
  /// Id of the client, whose favorites are copied.
  /// </summary>
  public string SourceClientId { get; set; } = string.Empty;

  /// <summary>
  /// Id of the client, who receives the favorites.
  /// </summary>
  public string TargetClientId { get; set; } = string.Empty;
}
