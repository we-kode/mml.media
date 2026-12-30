using System.Text.Json.Serialization;

namespace Media.Application.Types.Backup;

/// <summary>
/// Letter cases of the values in names of the backup.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BackupLetterCase>))]
public enum BackupLetterCase
{
  /// <summary>The value is not changed.</summary>
  Original = 0,

  /// <summary>Upper case.</summary>
  Upper = 1,

  /// <summary>Lower case.</summary>
  Lower = 2,
}
