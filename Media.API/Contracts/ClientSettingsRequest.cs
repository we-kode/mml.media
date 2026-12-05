using Media.Application.Models;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts;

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
