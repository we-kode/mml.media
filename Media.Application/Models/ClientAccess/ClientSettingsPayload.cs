using Media.Application.Constants.ClientAccess;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// Personal settings of a client. The values of the categories are kept as sent, the server does not interpret them.
/// </summary>
public class ClientSettingsPayload
{
  /// <summary>
  /// Version of the format of the settings.
  /// </summary>
  [Range(1, int.MaxValue)]
  public int Version { get; set; }

  /// <summary>
  /// Categories the client backs up.
  /// </summary>
  [Required]
  [MaxLength(ClientSettingsLimits.Categories)]
  public List<string> Categories { get; set; } = null!;

  /// <summary>
  /// Values of the settings by category name.
  /// </summary>
  [Required]
  public Dictionary<string, JsonElement> Values { get; set; } = null!;
}
