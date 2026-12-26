using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Loudness peaks of a record, from which the apps draw its waveform. It is removed together with the record.
/// </summary>
[Table("record_peaks")]
public class RecordPeaks
{
  /// <summary>
  /// Primary key and foreign key to the record.
  /// </summary>
  [Key]
  public Guid RecordId { get; set; }
  public Record Record { get; set; } = null!;

  /// <summary>
  /// Highest loudness of each equally long part of the record, from 0 (silence) to 255 (loudest part of the record).
  /// </summary>
  public byte[] Peaks { get; set; } = [];
}
