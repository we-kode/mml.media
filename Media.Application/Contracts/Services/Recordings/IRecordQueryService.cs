using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Recordings;
using Media.Application.Types.Recordings;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Recordings;

/// <summary>
/// Reads the records a requester may access. Clients never receive the groups of the records.
/// </summary>
public interface IRecordQueryService
{
  /// <summary>
  /// Checks whether the requester may access the record.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="scope">The scope of the requester.</param>
  RecordAccess Check(Guid id, ClientScope scope);

  /// <summary>
  /// Loads an accessible record, see <see cref="Check"/>.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="scope">The scope of the requester.</param>
  Record Get(Guid id, ClientScope scope);

  /// <summary>
  /// Loads a chunk of the records matching the filters, also by the meaning of the text.
  /// </summary>
  /// <param name="filter">The text searched for.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  Task<Records> List(string? filter, TagFilter tagFilter, ClientScope scope, int skip, int take);

  /// <summary>
  /// Loads a chunk of the folders by date, whose records match the filters.
  /// </summary>
  /// <param name="filter">The text searched for.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  Task<RecordFolders> ListFolder(string? filter, TagFilter tagFilter, ClientScope scope, int skip, int take);

  /// <summary>
  /// Loads the records similar to the record, the most similar first.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="take">Maximum number of records, at least 1 and at most the default size of a chunk.</param>
  Task<Records> Similar(Guid id, ClientScope scope, int take);

  /// <summary>
  /// Loads the records with the checksums.
  /// </summary>
  /// <param name="checksums">The checksums.</param>
  /// <param name="scope">The scope of the requester.</param>
  List<Record> ListByChecksums(List<string> checksums, ClientScope scope);

  /// <summary>
  /// Returns the record played after the record in the filtered list or null, if there is none.
  /// </summary>
  /// <param name="id">The played record.</param>
  /// <param name="filter">The text searched for.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="repeat">Whether the list starts again after its last record.</param>
  /// <param name="shuffle">Whether a random record is returned.</param>
  Task<Record?> Next(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat, bool shuffle);

  /// <summary>
  /// Returns the record before the record in the filtered list or null, if there is none.
  /// </summary>
  /// <param name="id">The played record.</param>
  /// <param name="filter">The text searched for.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="repeat">Whether the last record of the list comes before the first one.</param>
  Task<Record?> Previous(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat);

  /// <summary>
  /// Returns the records played after the record in the filtered list.
  /// </summary>
  /// <param name="id">The played record.</param>
  /// <param name="filter">The text searched for.</param>
  /// <param name="tagFilter">The filters by tags.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="repeat">Whether the list starts again after its last record.</param>
  /// <param name="count">Maximum number of records, 1 to 50.</param>
  Task<IList<Record>> Upcoming(Guid id, string? filter, TagFilter tagFilter, ClientScope scope, bool repeat, int count);
}
