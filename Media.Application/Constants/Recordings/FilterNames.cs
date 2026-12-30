namespace Media.Application.Constants.Recordings;

/// <summary>
/// Names of the filters, which a list request can invert with its list <c>inverted</c>. An inverted filter returns the entries matching none
/// of its values.
/// </summary>
public static class FilterNames
{
  /// <summary>
  /// Artists of records, including the artist names.
  /// </summary>
  public const string Artists = "artists";

  /// <summary>
  /// Genres of records, including the genre names.
  /// </summary>
  public const string Genres = "genres";

  /// <summary>
  /// Albums of records, including the album names.
  /// </summary>
  public const string Albums = "albums";

  /// <summary>
  /// Languages of records.
  /// </summary>
  public const string Languages = "languages";

  /// <summary>
  /// Groups of records.
  /// </summary>
  public const string Groups = "groups";

  /// <summary>
  /// Instances owning records.
  /// </summary>
  public const string Instances = "instances";

  /// <summary>
  /// Synchronization states of records.
  /// </summary>
  public const string SyncStates = "syncStates";

  /// <summary>
  /// Backup states of the records.
  /// </summary>
  public const string BackupStates = "backupStates";

  /// <summary>
  /// Statuses of audit entries.
  /// </summary>
  public const string Status = "status";

  /// <summary>
  /// Actions of audit entries.
  /// </summary>
  public const string Action = "action";

  /// <summary>
  /// Direction of audit entries.
  /// </summary>
  public const string Direction = "direction";

  /// <summary>
  /// Partner instances of audit entries.
  /// </summary>
  public const string Instance = "instance";
}
