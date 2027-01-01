using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Counters of the plays of a record on one day.
/// </summary>
[Table("stats_record_daily")]
public class StatsRecordDaily
{
  /// <summary>
  /// Day in the time zone of the server.
  /// </summary>
  public DateOnly Day { get; set; }

  /// <summary>
  /// Id of the played record. Not a foreign key, so counters of deleted records remain.
  /// </summary>
  public Guid RecordId { get; set; }

  /// <summary>
  /// Number of plays.
  /// </summary>
  public int Plays { get; set; }

  /// <summary>
  /// Number of plays which reached the end of the record.
  /// </summary>
  public int CompletedPlays { get; set; }

  /// <summary>
  /// Number of plays which were skipped.
  /// </summary>
  public int Skips { get; set; }

  /// <summary>
  /// Listened time in seconds.
  /// </summary>
  public long ListenedSeconds { get; set; }
}
