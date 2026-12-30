using Media.Application.Constants.ClientAccess;
using Media.Application.Models.ClientAccess;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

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

  /// <summary>
  /// Whether the names of the categories and the size of the settings are within the limits.
  /// </summary>
  public bool IsValid() =>
    Payload.Categories.TrueForAll(c => !string.IsNullOrWhiteSpace(c) && c.Length <= ClientSettingsLimits.CategoryLength)
    && JsonSerializer.SerializeToUtf8Bytes(Payload, JsonSerializerOptions.Web).Length <= ClientSettingsLimits.Size;
}
