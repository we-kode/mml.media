using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Types.Federation;
using System;
using System.Collections.Generic;

namespace Media.Application.Models.Recordings;

/// <summary>
/// Represents a record in the application
/// </summary>
public class Record
{
  /// <summary>
  /// Id of the record entry.
  /// </summary>
  public Guid RecordId { get; set; }

  /// <summary>
  /// The track number of the record.
  /// </summary>
  public int TrackNumber { get; set; }

  /// <summary>
  /// Title of the record or null if no one provided.
  /// </summary>
  public string Title { get; set; }

  /// <summary>
  /// The artists or null if no one provided.
  /// </summary>
  public string? Artist { get; set; }

  /// <summary>
  /// Genre of the record or null if no one provided.
  /// </summary>
  public string? Genre { get; set; }

  /// <summary>
  /// Album of the record or null if no one provided.
  /// </summary>
  public string? Album { get; set; }

  /// <summary>
  /// Id of the album of the record or null if no one provided.
  /// </summary>
  public Guid? AlbumId { get; set; }

  /// <summary>
  /// Id of the artist of the record or null if no one provided.
  /// </summary>
  public Guid? ArtistId { get; set; }

  /// <summary>
  /// Id of the genre of the record or null if no one provided.
  /// </summary>
  public Guid? GenreId { get; set; }

  /// <summary>
  /// Id of the language of the record or null if no one provided.
  /// </summary>
  public Guid? LanguageId { get; set; }

  /// <summary>
  /// Language of the record or null if no one provided.
  /// </summary>
  public string? Language { get; set; }

  /// <summary>
  /// Date when the record was last time modified.
  /// </summary>
  public DateTime Date { get; set; }

  /// <summary>
  /// The duration of the record in microseconds.
  /// </summary>
  public double Duration { get; set; }

  /// <summary>
  /// The bitrate of the record.
  /// </summary>
  public int Bitrate { get; set; }

  /// <summary>
  /// The cover of this record.
  /// </summary>
  public string? Cover { get; set; }

  /// <summary>
  ///  Checksum of the record.
  /// </summary>
  public string? Checksum { get; set; }

  /// <summary>
  /// Indicates whether the record is locked.
  /// </summary>
  public bool Locked { get; set; }

  /// <summary>
  /// The name of the instance, which is the owner of the record. This is used to identify the instance that owns the record in a multi-instance setup.
  /// </summary>
  public string OwnerInstance { get; set; }

  /// <summary>
  /// List of groups the record is assigned to.
  /// </summary>
  public ICollection<Group> Groups { get; set; }

  /// <summary>
  /// The synchronization state of the record with partner instances. Only set in lists of records.
  /// </summary>
  public RecordSyncState SyncState { get; set; }

  /// <summary>
  /// Whether the record has a transcript.
  /// </summary>
  public bool HasTranscript { get; set; }

  /// <summary>
  /// Inits a record.
  /// </summary>
  /// <param name="recordId">Id of the record entry.</param>
  /// <param name="title">Title of the record.</param>
  /// <param name="tracknumber">The track number of the record.</param>
  /// <param name="artist">The artists or null if no one provided.</param>
  /// <param name="date">Date when the record was last time modified.</param>
  /// <param name="duration">The duration of the record in microseconds.</param>
  /// <param name="bitrate">The bitrate of the record.</param>
  /// <param name="groups">List of groups the record is assigned to.</param>
  /// <param name="album">The album of the record.</param>
  /// <param name="genre">The genre of the record.</param>
  /// <param name="language">The language of the record.</param>
  /// <param name="checksum">The checksum of record.</param>
  /// <param name="cover">The file name of the cover.</param>
  /// <param name="isLocked">Indicates whether the record is locked.</param>
  /// <param name="ownerInstance">The owner of the record.</param>
  public Record(Guid recordId, string title, int tracknumber, string? artist, DateTime date, TimeSpan duration, int bitrate, ICollection<Group> groups, string album = "", string genre = "", string language = "", string checksum = "", string cover = "", bool isLocked = false, string ownerInstance = "")
  {
    RecordId = recordId;
    Title = title;
    TrackNumber = tracknumber;
    Artist = artist;
    Album = album;
    Genre = genre;
    Language = language;
    Date = date;
    Duration = duration.TotalMilliseconds;
    Checksum = checksum;
    Groups = groups ?? [];
    Bitrate = bitrate;
    Cover = cover;
    Locked = isLocked;
    OwnerInstance = ownerInstance;
  }

  public Record(Guid recordId, string title, string ownerInstance)
  {
    RecordId = recordId;
    Title = title;
    OwnerInstance = ownerInstance;
    Groups = [];
  }
}
