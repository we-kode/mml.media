using System.Text.Json.Serialization;

namespace Media.Application.Types.Backup;

/// <summary>
/// Types of the parts folder and file names of the backup are composed of.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BackupPartType>))]
public enum BackupPartType
{
  /// <summary>Fixed text.</summary>
  Text = 0,

  /// <summary>Year of the record.</summary>
  Year = 1,

  /// <summary>Month of the record as number or name.</summary>
  Month = 2,

  /// <summary>Day of the month of the record.</summary>
  Day = 3,

  /// <summary>Name of the day of the week of the record.</summary>
  Weekday = 4,

  /// <summary>Number of the session of the day.</summary>
  Session = 5,

  /// <summary>Name of the session.</summary>
  SessionName = 6,

  /// <summary>Track number.</summary>
  TrackNumber = 7,

  /// <summary>Genre.</summary>
  Genre = 8,

  /// <summary>Title.</summary>
  Title = 9,

  /// <summary>Artist.</summary>
  Artist = 10,

  /// <summary>Album.</summary>
  Album = 11,

  /// <summary>Language.</summary>
  Language = 12,

  /// <summary>Name of the uploaded file without extension.</summary>
  FileName = 13,
}
