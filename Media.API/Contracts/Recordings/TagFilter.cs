using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Types.Backup;
using Media.Application.Types.Federation;
using Media.Application.Types.Recordings;
using System;
using System.Collections.Generic;

namespace Media.API.Contracts.Recordings;

/// <summary>
/// Includes ids of tags for which the list should be filtered.
/// </summary>
public class TagFilter
{
  /// <summary>
  /// List of artist ids.
  /// </summary>
  public IList<Guid> Artists { get; set; }

  /// <summary>
  /// List of artist names.
  /// </summary>
  public IList<string> ArtistNames { get; set; }

  /// <summary>
  /// List of genre ids.
  /// </summary>
  public IList<Guid> Genres { get; set; }

  /// <summary>
  /// List of genre names.
  /// </summary>
  public IList<string> GenreNames { get; set; }

  /// <summary>
  /// List of album ids.
  /// </summary>
  public IList<Guid> Albums { get; set; }

  /// <summary>
  /// List of album names.
  /// </summary>
  public IList<string> AlbumNames { get; set; }

  /// <summary>
  /// List of language ids.
  /// </summary>
  public IList<Guid> Languages { get; set; }

  /// <summary>
  /// List of group ids.
  /// </summary>
  public IList<Guid> Groups { get; set; }

  /// <summary>
  /// Date filter start date.
  /// </summary>
  public DateTime? StartDate { get; set; }

  /// <summary>
  /// Date filter end date.
  /// </summary>
  public DateTime? EndDate { get; set; }

  /// <summary>
  /// Only records without any group are returned if set.
  /// </summary>
  public bool Unassigned { get; set; }

  /// <summary>
  /// Names of the instances owning the records.
  /// </summary>
  public IList<string> Instances { get; set; }

  /// <summary>
  /// Only records in one of these synchronization states are returned if not empty.
  /// </summary>
  public IList<RecordSyncState> SyncStates { get; set; }

  /// <summary>
  /// States of the backup of the records.
  /// </summary>
  public IList<RecordBackupState> BackupStates { get; set; } = [];

  /// <summary>
  /// File names of covers. Only considered by lists of records.
  /// </summary>
  public IList<string> Covers { get; set; } = [];

  /// <summary>
  /// Groups of the client whose records are hidden. A record stays visible while it is in another group of the client. Ignored for admins.
  /// </summary>
  public IList<Guid> ExcludedGroups { get; set; } = [];

  /// <summary>
  /// Names of the filters, which return the records matching none of their values instead of one of them, see
  /// <see cref="Application.Constants.Recordings.FilterNames"/>.
  /// </summary>
  public IList<string> Inverted { get; set; } = [];

  /// <summary>
  /// Order of the returned records, by date if not set. Lists of folders ignore it.
  /// </summary>
  public RecordSort Sort { get; set; }

  public TagFilter()
  {
    Artists = [];
    ArtistNames = [];
    Genres = [];
    GenreNames = [];
    Albums = [];
    AlbumNames = [];
    Languages = [];
    Groups = [];
    Instances = [];
    SyncStates = [];
  }
}
