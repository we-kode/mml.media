using Media.Application.Models.Library;
using Media.Application.Types.Library;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.Library;

/// <summary>
/// Manages the genres, artists and albums of the library.
/// </summary>
public interface ILibraryRepository
{
  /// <summary>
  /// Loads a chunk of entries by name.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="filter">Text, which must be part of the name.</param>
  /// <param name="unassigned">Only entries, which are not used, are returned if set.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  LibraryEntries List(LibraryType type, string? filter, bool unassigned, int skip, int take);

  /// <summary>
  /// Loads entries. Ids without entry are left out.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="ids">Ids of the entries.</param>
  IList<LibraryEntry> Get(LibraryType type, IEnumerable<Guid> ids);

  /// <summary>
  /// Returns another entry with the same name ignoring case and surrounding spaces, or null.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="id">Id of the entry, which is not returned.</param>
  /// <param name="name">The name.</param>
  LibraryEntry? FindDuplicate(LibraryType type, Guid id, string name);

  /// <summary>
  /// Locks entries until the end of the transaction, so they cannot be assigned or deleted meanwhile.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="ids">Ids of the entries.</param>
  /// <returns>True, if all entries exist.</returns>
  bool Lock(LibraryType type, IReadOnlyCollection<Guid> ids);

  /// <summary>
  /// Adds an entry.
  /// </summary>
  /// <param name="type">Type of the entry.</param>
  /// <param name="name">The name.</param>
  Task Create(LibraryType type, string name);

  /// <summary>
  /// Changes the name of an entry, also in the validation of uploads.
  /// </summary>
  /// <param name="type">Type of the entry.</param>
  /// <param name="id">Id of the entry.</param>
  /// <param name="name">The new name.</param>
  Task Rename(LibraryType type, Guid id, string name);

  /// <summary>
  /// Replaces an entry in all records, rules and settings by another one and deletes it. Settings of the remaining entry are kept.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="id">Id of the entry to be replaced.</param>
  /// <param name="targetId">Id of the remaining entry.</param>
  Task Merge(LibraryType type, Guid id, Guid targetId);

  /// <summary>
  /// Deletes entries.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="ids">Ids of the entries.</param>
  Task Delete(LibraryType type, IReadOnlyCollection<Guid> ids);

  /// <summary>
  /// Returns the ids of the records of this instance with the entry.
  /// </summary>
  /// <param name="type">Type of the entry.</param>
  /// <param name="id">Id of the entry.</param>
  IList<Guid> OwnRecordIds(LibraryType type, Guid id);
}
