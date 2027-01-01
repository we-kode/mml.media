using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Link of a record to its file in the backup folder. It is removed together with the record, the file is kept.
/// </summary>
[Table("record_backups")]
public class RecordBackup
{
  /// <summary>
  /// Primary key and foreign key to the record.
  /// </summary>
  [Key]
  public Guid RecordId { get; set; }
  public Record Record { get; set; } = null!;

  /// <summary>
  /// Path of the file within the backup folder or null, if it is not determined yet.
  /// </summary>
  public string? Path { get; set; }

  /// <summary>
  /// Number of the session the record was uploaded in or null.
  /// </summary>
  public int? Session { get; set; }

  /// <summary>
  /// Name of the session the record was uploaded in or null.
  /// </summary>
  public string? SessionName { get; set; }

  /// <summary>
  /// Name of the uploaded file without extension or null.
  /// </summary>
  public string? FileName { get; set; }

  /// <summary>
  /// State of the file.
  /// </summary>
  public int State { get; set; }

  /// <summary>
  /// Fingerprint of the metadata written to the file last or null, if the file is not created yet. It is empty for a linked file, whose tags are not
  /// written yet.
  /// </summary>
  public string? Fingerprint { get; set; }

  /// <summary>
  /// Whether the file is moved to the path of the current rule.
  /// </summary>
  public bool Rename { get; set; }

  /// <summary>
  /// Size of the file in bytes, when it was written last.
  /// </summary>
  public long? Size { get; set; }

  /// <summary>
  /// Modification date of the file, when it was written last.
  /// </summary>
  public DateTime? ModifiedAt { get; set; }

  /// <summary>
  /// Date, when the file was written last.
  /// </summary>
  public DateTime? WrittenAt { get; set; }

  /// <summary>
  /// Number of failed attempts since the file was written last.
  /// </summary>
  public int Attempts { get; set; }

  /// <summary>
  /// Date from which the file is written again, if its metadata changed.
  /// </summary>
  public DateTime NextAttemptAt { get; set; }

  /// <summary>
  /// Code of the last error or null.
  /// </summary>
  public string? LastError { get; set; }

  /// <summary>
  /// Date when the link was created.
  /// </summary>
  public DateTime CreatedAt { get; set; }
}
