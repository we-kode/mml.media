using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Recordings;

/// <summary>
/// Inits a record.
/// </summary>
/// <param name="recordId">Id of the record entry.</param>
/// <param name="title">Title of the record.</param>
/// <param name="artist">The artists or null if no one provided.</param>
/// <param name="groups">List of groups the record is assigned to.</param>
public class RecordChangeRequest(Guid recordId, string title, string? artist, ICollection<Group> groups)
{
  /// <summary>
  /// Id of the record entry.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  public Guid RecordId { get; set; } = recordId;

  /// <summary>
  /// Title of the record or null if no one provided.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  public string Title { get; set; } = title;

  /// <summary>
  /// The artists or null if no one provided.
  /// </summary>
  public string? Artist { get; set; } = artist;

  /// <summary>
  /// Genre of the record or null if no one provided.
  /// </summary>
  public string? Genre { get; set; }

  /// <summary>
  /// Album of the record or null if no one provided.
  /// </summary>
  public string? Album { get; set; }

  /// <summary>
  /// Language of the record or null if no one provided.
  /// </summary>
  public string? Language { get; set; }

  /// <summary>
  /// Indicates whether the record is locked.
  /// </summary>
  public bool Locked { get; set; }

  /// <summary>
  /// The new cover of this record as JPEG or PNG image or empty to keep the cover.
  /// </summary>
  public byte[] Cover { get; set; } = [];

  /// <summary>
  /// Id of the chosen cover of the cover library or null. Ignored, if a new cover is given.
  /// </summary>
  public Guid? CoverId { get; set; }

  /// <summary>
  /// The track number of the record or null to keep it.
  /// </summary>
  [Range(0, int.MaxValue)]
  public int? TrackNumber { get; set; }

  /// <summary>
  /// Indicates whether the cover is removed, if no new cover is given.
  /// </summary>
  public bool RemoveCover { get; set; }

  /// <summary>
  /// List of groups the record is assigned to.
  /// </summary>
  public ICollection<Group> Groups { get; set; } = groups ?? [];
}
