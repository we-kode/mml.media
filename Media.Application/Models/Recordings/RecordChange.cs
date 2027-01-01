using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using System;
using System.Linq;

namespace Media.Application.Models.Recordings;

/// <summary>
/// The change of a record by an admin.
/// </summary>
/// <param name="Existing">The stored record.</param>
/// <param name="Record">The record with the new values.</param>
/// <param name="Cover">The new cover or empty.</param>
/// <param name="CoverId">Id of the chosen cover of the library or null. Ignored, if a new cover is given.</param>
/// <param name="RemoveCover">Whether the cover is removed, if no other cover is given.</param>
public record RecordChange(Record Existing, Record Record, byte[] Cover, Guid? CoverId, bool RemoveCover)
{
  /// <summary>Whether metadata or the cover are changed.</summary>
  public bool ChangesMetadata => Cover.Length > 0 || CoverId.HasValue || RemoveCover
    || Existing.TrackNumber != Record.TrackNumber
    || Existing.Title != Record.Title
    || Differs(Existing.Artist, Record.Artist)
    || Differs(Existing.Genre, Record.Genre)
    || Differs(Existing.Album, Record.Album)
    || Differs(Existing.Language, Record.Language);

  /// <summary>Whether the groups are changed.</summary>
  public bool ChangesGroups => !Existing.Groups.Select(g => g.Id).ToHashSet().SetEquals(Record.Groups.Select(g => g.Id));

  /// <summary>Whether the record is locked or unlocked.</summary>
  public bool ChangesLock => Existing.Locked != Record.Locked;

  private static bool Differs(string? value, string? other) => (value ?? string.Empty) != (other ?? string.Empty);
}
