using System.Text.Json;

namespace Media.Application.Models.Backup;

/// <summary>
/// Requests the backup of an uploaded file.
/// </summary>
/// <param name="Session">Number of the session of the day or null.</param>
/// <param name="SessionName">Name of the session or null.</param>
public record UploadBackup(int? Session = null, string? SessionName = null)
{
  /// <summary>
  /// Reads the request.
  /// </summary>
  /// <param name="json">The request as json.</param>
  /// <returns>The request or null, if it is not valid.</returns>
  public static UploadBackup? Parse(string json)
  {
    try
    {
      return JsonSerializer.Deserialize<UploadBackup>(json, JsonSerializerOptions.Web) is { Session: null or > 0 } backup ? backup : null;
    }
    catch (JsonException)
    {
      return null;
    }
  }
}
