using Media.Application.Models.ClientAccess;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// Personal settings a client backs up on the server.
/// </summary>
public class ClientSettingsRequest
{
  /// <summary>
  /// The settings.
  /// </summary>
  [Required]
  public ClientSettingsPayload Payload { get; set; } = null!;

  /// <summary>
  /// Transfer revision known by the client.
  /// </summary>
  public long TransferRevision { get; set; }
}
