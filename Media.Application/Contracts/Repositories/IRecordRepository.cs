using Media.Application.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories;

public interface IRecordRepository
{
  /// <summary>
  /// Stores the given metadata in index store.
  /// </summary>
  /// <param name="metaData"><see cref="RecordMetaData"/> to be stored.</param>
  /// <param name="groups">The groups of the record to be stored.</param>
  void SaveMetaData(RecordMetaData metaData, List<Guid> groups);

  /// <summary>
  /// Checks if one file is already indexed.
  /// </summary>
  /// <param name="checksum">Checksum of the file to be checked.</param>
  /// <returns>True, if index exists.</returns>
  bool IsIndexed(string checksum);

  /// <summary>
  /// Returns the given record as file stream.
  /// </summary>
  /// <param name="id">Id of record to be streamed.</param>
  /// <returns><see cref="Stream"/></returns>
  RecordStream StreamRecord(Guid id);

  /// <summary>
  /// Checks if one record has a group in given client groups.
  /// </summary>
  /// <param name="id">Id of the record to be checked.</param>
  /// <param name="clientGroups">List of groups.</param>
  /// <returns>True, if record is in one of the given groups.</returns>
  bool IsInGroup(Guid id, IEnumerable<Guid> clientGroups);

  /// <summary>
  /// Returns the ids of the records, which exist and are in one of the groups.
  /// </summary>
  /// <param name="ids">Ids of the records to be checked.</param>
  /// <param name="clientGroups">List of groups.</param>
  Task<IList<Guid>> InGroups(IEnumerable<Guid> ids, IList<Guid> clientGroups);

  /// <summary>
  /// Loads list of records.
  /// </summary>
  /// <param name="filter">Records will be filtered by given filter</param>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filterByGroups">True if records will be filtered by groups.</param>
  /// <param name="groups">List of groups for which the records will be loaded.</param>
  /// <param name="skip">Elements to be skipped. default <see cref="List.Skip"/></param>
  /// <param name="take">Elements to be loaded in one chunk. Default <see cref="List.Take"/></param>
  /// <returns><see cref="Records"/></returns>
  Records List(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip = Constants.List.Skip, int take = Constants.List.Take);

  /// <summary>
  /// Loads list of record folders.
  /// </summary>
  /// <param name="filter">Records will be filtered by given filter</param>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filterByGroups">True if records will be filtered by groups.</param>
  /// <param name="groups">List of groups for which the records will be loaded.</param>
  /// <param name="skip">Elements to be skipped. default <see cref="List.Skip"/></param>
  /// <param name="take">Elements to be loaded in one chunk. Default <see cref="List.Take"/></param>
  /// <returns><see cref="Records"/></returns>
  RecordFolders ListFolder(string? filter, TagFilter tagFilter, bool filterByGroups, IList<Guid> groups, int skip, int take);

  /// <summary>
  /// Lists the next record id in filtered list or null.
  /// </summary>
  /// <param name="id">Id of the actual record.</param>
  /// <param name="filter">Record title will be filtered by given filter.</param>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filterByGroups">True if records will be filtered by groups.</param>
  /// <param name="clientGroups">List of groups for which the records will be loaded.</param>
  /// <param name="repeat">If set, records will be loaded endless.</param>
  /// <param name="shuffle">If set, a random record id will be returned.</param>
  /// <returns><see cref="Guid"/> or null if no next record exists.</returns>
  Record? Next(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, bool shuffle);

  /// <summary>
  /// Lists the records that follow the actual record in the filtered list, in the order <see cref="Next"/> plays them.
  /// </summary>
  /// <param name="id">Id of the actual record.</param>
  /// <param name="filter">Record title will be filtered by given filter.</param>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filterByGroups">True if records will be filtered by groups.</param>
  /// <param name="clientGroups">List of groups for which the records will be loaded.</param>
  /// <param name="repeat">If set, the list continues with the first record after the last one.</param>
  /// <param name="count">Maximum number of records returned.</param>
  /// <returns>The following records, empty if none follow.</returns>
  IList<Record> Upcoming(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat, int count);

  /// <summary>
  /// Returns the stored loudness peaks of the record or null if they were not measured yet.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <returns>The peaks or null.</returns>
  byte[]? Peaks(Guid id);

  /// <summary>
  /// Stores the loudness <paramref name="peaks"/> of the record.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <param name="peaks">The measured peaks.</param>
  void SavePeaks(Guid id, byte[] peaks);

  /// <summary>
  /// Returns the ids of the records without stored peaks, the newest first.
  /// </summary>
  /// <returns>The ids.</returns>
  IList<Guid> WithoutPeaks();

  /// <summary>
  /// Returns the path and the duration of the audio file of the record.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <returns>Path and duration of the file.</returns>
  (string Path, TimeSpan Duration) AudioFile(Guid id);

  /// <summary>
  /// Checks if on record exists.
  /// </summary>
  /// <param name="id">Id of record to be checked.</param>
  /// <returns>True if record exists.</returns>
  bool Exists(Guid id);

  /// <summary>
  /// Lists the previous record id in filtered list or null.
  /// </summary>
  /// <param name="id">Id of the actual record.</param>
  /// <param name="filter">Record title will be filtered by given filter.</param>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filterByGroups">True if records will be filtered by groups.</param>
  /// <param name="clientGroups">List of groups for which the records will be loaded.</param>
  /// <param name="repeat">If set, records will be loaded endless.</param>
  /// <returns><see cref="Guid"/> or null if no next record exists.</returns>
  Record? Previous(Guid id, string? filter, TagFilter tagFilter, bool filterByGroups, IEnumerable<Guid> clientGroups, bool repeat);

  /// <summary>
  /// Loads record.
  /// </summary>
  /// <param name="id">Id of record to be loaded.</param>
  /// <returns><see cref="Record"/></returns>
  Record GetRecord(Guid id);

  /// <summary>
  /// Tries to load record.
  /// </summary>
  /// <param name="id">Id of record to be loaded.</param>
  /// <returns><see cref="Record"/></returns>
  Record? TryGetRecord(Guid id);

  /// <summary>
  /// Returns the existing records with the given ids. Unknown ids are ignored.
  /// </summary>
  /// <param name="ids">Ids of the records.</param>
  /// <returns>List of <see cref="Record"/>.</returns>
  IList<Record> GetRecordsByIds(IEnumerable<Guid> ids);

  /// <summary>
  /// Returns the ids of the given ids, which belong to existing records.
  /// </summary>
  /// <param name="ids">Ids of the records.</param>
  /// <returns>Ids of the existing records.</returns>
  IList<Guid> GetExistingIds(IEnumerable<Guid> ids);

  /// <summary>
  /// Updates one record.
  /// </summary>
  /// <param name="record"><see cref="Record"/> to be updated.</param>
  /// <param name="references">Reference guids to be set.</param>
  /// <param name="fromOwner">Updates the metadata even if the record is owned by another instance. Only set it for changes sent by the owner.</param>
  Task Update(Record record, (Guid? artistId, Guid? albumId, Guid? genreId, Guid? languageId) references, bool fromOwner = false);

  /// <summary>
  /// Remove the given record.
  /// </summary>
  /// <param name="recordId">Record that should be removed.</param>
  /// <returns></returns>
  Task RemoveRecord(Guid recordId);

  /// <summary>
  /// Returns physical file path of one record
  /// </summary>
  /// <param name="id">Record id</param>
  /// <returns>Path of record as string.</returns>
  string GetFilePath(Guid id);

  /// <summary>
  /// Loads records by checksums filtered by client groups.
  /// </summary>
  /// <param name="checksums">Checksums to be checked.</param>
  /// <param name="clientGroups">Groups the client is in.</param>
  /// <returns>List of Records.</returns>
  List<Record> GetRecords(List<string> checksums, IList<Guid> clientGroups);

  /// <summary>
  /// Loads records ids by folder.
  /// </summary>
  /// <param name="folder">Folder to load record ids for.</param>
  /// <returns>List of Records ids.</returns>
  List<Guid> GetRecords(RecordFolder folder);

  /// <summary>
  /// Assigns items to groups.
  /// </summary>
  /// <param name="items">Ids of items.</param>
  /// <param name="initGroups">The ids of the init selected groups.</param>
  /// <param name="groups">Ids of groups.</param>
  void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups);

  /// <summary>
  /// Assigns items to groups.
  /// </summary>
  /// <param name="items">Items to be assigned.</param>
  /// <param name="initGroups">The ids of the init selected groups.</param>
  /// <param name="groups">Ids of groups.</param>
  void AssignFolder(IEnumerable<RecordFolder> items, List<Guid> initGroups, List<Guid> groups);

  /// <summary>
  /// Locks or unlocks records.
  /// </summary>
  /// <param name="items">Records to be locked or unlocked.</param>
  void Lock(List<Guid> items);

  /// <summary>
  /// Locks or unlocks items in folders.
  /// </summary>
  /// <param name="items">Folders to be locked or unlocked.</param>
  void LockFolder(IEnumerable<RecordFolder> items);

  /// <summary>
  /// Loads assigned groups of given items.
  /// </summary>
  /// <param name="items">Groups should be loaded.</param>
  /// <returns>Ids of assigned groups.</returns>
  Groups GetAssignedGroups(List<Guid> items);

  /// <summary>
  /// Loads assigned groups of given items.
  /// </summary>
  /// <param name="clients">Groups should be loaded.</param>
  /// <returns>Ids of assigned groups.</returns>
  Groups GetAssignedFolderGroups(IEnumerable<RecordFolder> folders);

  /// <summary>
  /// Returns the ids of all records owned by the given instance.
  /// </summary>
  /// <param name="ownerInstance">The name of the owning instance.</param>
  /// <returns>Ids of the records.</returns>
  IList<Guid> GetRecordIdsByOwner(string ownerInstance);

  /// <summary>
  /// Returns the id of the record with the given checksum or null if it does not exist.
  /// </summary>
  /// <param name="checksum">The checksum of the record.</param>
  /// <returns>Id of the record or null.</returns>
  Guid? GetRecordIdByChecksum(string checksum);

  /// <summary>
  /// Returns the names of all instances owning records, ordered by name.
  /// </summary>
  /// <returns>The instance names.</returns>
  IList<string> GetOwnerInstances();

  /// <summary>
  /// Checks whether a record uses the cover with the given file name.
  /// </summary>
  /// <param name="fileName">The file name of the cover.</param>
  /// <returns>True if at least one record uses the cover.</returns>
  bool IsCoverUsed(string fileName);

  /// <summary>
  /// Returns the file names of all covers used by records.
  /// </summary>
  /// <returns>The file names.</returns>
  ISet<string> GetUsedCovers();

  /// <summary>
  /// Replaces the title of a record of this instance, if the title was taken from the file name.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="title">The new title.</param>
  /// <returns>False if the title was not taken from the file name, e.g. because an admin changed it meanwhile.</returns>
  bool ReplaceFileNameTitle(Guid id, string title);

  /// <summary>
  /// Returns ids and titles of all records, or of the records in the groups.
  /// </summary>
  /// <param name="filterByGroups">Whether only records of the groups are returned.</param>
  /// <param name="groups">The groups of the client.</param>
  IList<(Guid Id, string Title)> Titles(bool filterByGroups, IList<Guid> groups);
}
