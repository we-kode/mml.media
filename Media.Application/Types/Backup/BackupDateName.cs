using System.Text.Json.Serialization;

namespace Media.Application.Types.Backup;

/// <summary>
/// Lengths of the names of months and days of the week.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BackupDateName>))]
public enum BackupDateName
{
  /// <summary>The abbreviated name.</summary>
  Short = 0,

  /// <summary>The full name.</summary>
  Long = 1,
}
