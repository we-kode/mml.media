using Media.Application.Models.Library;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.Library;

/// <summary>
/// Manages the covers of the cover library.
/// </summary>
public interface ICoverRepository
{
  /// <summary>
  /// Loads a chunk of covers, newest first.
  /// </summary>
  /// <param name="filter">Text, which must be part of the name or of the artist or album of a record with the cover.</param>
  /// <param name="unassigned">Only covers, which are neither used nor a default, are returned if set.</param>
  /// <param name="reference">Only covers, which are the default of this genre, artist or album, are returned if set.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  Covers List(string? filter, bool unassigned, LibraryReference? reference, int skip, int take);

  /// <summary>
  /// Loads covers. Ids without cover are left out.
  /// </summary>
  /// <param name="ids">Ids of the covers.</param>
  IList<Cover> Get(IEnumerable<Guid> ids);

  /// <summary>
  /// Returns the cover stored in the file or null.
  /// </summary>
  /// <param name="fileName">Name of the file.</param>
  Cover? Find(string fileName);

  /// <summary>
  /// Adds a cover, if no cover is stored in the file yet.
  /// </summary>
  /// <param name="fileName">Name of the file.</param>
  Task Ensure(string fileName);

  /// <summary>
  /// Adds the covers of all records, which are not part of the library yet.
  /// </summary>
  Task Import();

  /// <summary>
  /// Locks covers until the end of the transaction.
  /// </summary>
  /// <param name="ids">Ids of the covers.</param>
  /// <returns>True, if all covers exist.</returns>
  bool Lock(IReadOnlyCollection<Guid> ids);

  /// <summary>
  /// Changes the name of a cover and what it is the default of. Unknown genres, artists and albums are ignored.
  /// </summary>
  /// <param name="id">Id of the cover.</param>
  /// <param name="change">The new values.</param>
  Task Update(Guid id, CoverChange change);

  /// <summary>
  /// Replaces the file of a cover, also in all records.
  /// </summary>
  /// <param name="id">Id of the cover.</param>
  /// <param name="fileName">Name of the new file.</param>
  Task ReplaceFile(Guid id, string fileName);

  /// <summary>
  /// Replaces a cover in all records by another one and deletes it. The remaining cover takes over the criteria, if it has none.
  /// </summary>
  /// <param name="id">Id of the cover to be replaced.</param>
  /// <param name="targetId">Id of the remaining cover.</param>
  Task Merge(Guid id, Guid targetId);

  /// <summary>
  /// Deletes covers. Their files are kept.
  /// </summary>
  /// <param name="ids">Ids of the covers.</param>
  Task Delete(IReadOnlyCollection<Guid> ids);

  /// <summary>
  /// Returns the ids of the records of this instance with the cover.
  /// </summary>
  /// <param name="fileName">Name of the file.</param>
  IList<Guid> OwnRecordIds(string fileName);

  /// <summary>
  /// Returns the file of the most specific cover, whose criteria match the names ignoring case and surrounding spaces.
  /// </summary>
  /// <param name="genre">Genre of the record or null.</param>
  /// <param name="artist">Artist of the record or null.</param>
  /// <param name="album">Album of the record or null.</param>
  /// <returns>Name of the file or null, if no cover matches.</returns>
  string? Match(string? genre, string? artist, string? album);

  /// <summary>
  /// Returns the names of all files, which belong to a cover or a record.
  /// </summary>
  ISet<string> UsedFiles();
}
