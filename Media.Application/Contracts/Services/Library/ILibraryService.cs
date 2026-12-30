using Media.Application.Models.Library;
using Media.Application.Types.Library;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Library;

/// <summary>
/// Changes the genres, artists and albums of the library and informs partners about changed records.
/// </summary>
public interface ILibraryService
{
  /// <summary>
  /// Adds an entry, unless another entry has the name already.
  /// </summary>
  /// <param name="type">Type of the entry.</param>
  /// <param name="name">The name.</param>
  /// <returns>The result with the entry, which has the name already.</returns>
  Task<LibraryResult<LibraryEntry>> Create(LibraryType type, string name);

  /// <summary>
  /// Changes the name of an entry, unless another entry has the name already.
  /// </summary>
  /// <param name="type">Type of the entry.</param>
  /// <param name="id">Id of the entry.</param>
  /// <param name="name">The new name.</param>
  /// <returns>The result with the entry, which has the name already.</returns>
  Task<LibraryResult<LibraryEntry>> Rename(LibraryType type, Guid id, string name);

  /// <summary>
  /// Replaces an entry in all records, rules and settings by another one and deletes it.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="id">Id of the entry to be replaced.</param>
  /// <param name="targetId">Id of the remaining entry.</param>
  Task<LibraryResult<LibraryEntry>> Merge(LibraryType type, Guid id, Guid targetId);

  /// <summary>
  /// Deletes entries, if none of them is used.
  /// </summary>
  /// <param name="type">Type of the entries.</param>
  /// <param name="ids">Ids of the entries.</param>
  /// <returns>The result with the entries, which are still used.</returns>
  Task<LibraryResult<LibraryEntry>> Delete(LibraryType type, IReadOnlyCollection<Guid> ids);
}
