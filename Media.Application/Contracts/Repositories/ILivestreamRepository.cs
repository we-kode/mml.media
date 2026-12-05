using Media.Application.Models;
using Media.Application.Models.Options;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories;

public interface ILivestreamRepository
{
  /// <summary>
  /// Assigns items to groups.
  /// </summary>
  /// <param name="items">Ids of items.</param>
  /// <param name="initGroups">The ids of the init selected groups.</param>
  /// <param name="groups">Ids of groups.</param>
  void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups);

  /// <summary>
  /// Deletes one livestream.
  /// </summary>
  /// <param name="id">id of stream to be deleted.</param>
  Task Delete(Guid id);

  /// <summary>
  /// Checks if one stream exists.
  /// </summary>
  /// <param name="id">Id of stream to be checked.</param>
  /// <returns>True, if exists.</returns>
  bool Exists(Guid id);

  /// <summary>
  /// Loads assigned groups of given items.
  /// </summary>
  /// <param name="items">Groups should be loaded.</param>
  /// <returns>Ids of assigned groups.</returns>
  Groups GetAssignedGroups(List<Guid> items);

  /// <summary>
  /// Checks, if user is in group with the given stream.
  /// </summary>
  /// <param name="id">The id of the stream</param>
  /// <param name="clientGroups">Groups of the user.</param>
  /// <returns>True, if the stream exists and the user is in one group with it.</returns>
  bool IsInGroup(Guid id, IList<Guid> clientGroups);

  /// <summary>
  /// Returns the ids of the streams, which exist and are in one of the groups.
  /// </summary>
  /// <param name="ids">Ids of the streams to be checked.</param>
  /// <param name="clientGroups">Groups of the user.</param>
  Task<IList<Guid>> InGroups(IEnumerable<Guid> ids, IList<Guid> clientGroups);

  /// <summary>
  /// Loads list of livestreams.
  /// </summary>
  /// <param name="filter">Streams will be filtered by given filter.</param>
  /// <param name="filterByGroups">True if the streams will be filtered by groups and returned without their groups.</param>
  /// <param name="clientGroups">List of groups for which the stream will be loaded.</param>
  /// <param name="skip">Elements to be skipped. default <see cref="List.Skip"/></param>
  /// <param name="take">Elements to be loaded in one chunk. Default <see cref="List.Take"/></param>
  /// <returns><see cref="Livestreams"/></returns>
  Livestreams List(string? filter, bool filterByGroups, IList<Guid> clientGroups, int skip, int take);


  /// <summary>
  /// Loads settings of one livestream.
  /// </summary>
  /// <param name="id">Id of stream to be loaded.</param>
  /// <returns><see cref="LivestreamSettings"/></returns>
  LivestreamSettings Load(Guid id);

  /// <summary>
  /// Loads the settings of all livestreams.
  /// </summary>
  /// <returns>The settings of all livestreams.</returns>
  IList<LivestreamSettings> LoadAll();

  /// <summary>
  /// Loads the salted hash of the credentials for sending to one livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The hash or null, if the livestream does not exist or has no credentials for sending.</returns>
  string? LoadPushSecretHash(Guid id);

  /// <summary>
  /// Loads the encrypted credentials of the source of one livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The encrypted credentials or null, if none are stored.</returns>
  string? LoadProtectedSecret(Guid id);

  /// <summary>
  /// Updates or creates a stream entry. The credentials for sending are removed, if the source type does not receive from encoders.
  /// </summary>
  /// <param name="value">Settings to be stored.</param>
  /// <param name="protectedSecret">Encrypted credentials of the source or null to remove them.</param>
  Task Update(LivestreamSettings value, string? protectedSecret);

  /// <summary>
  /// Starts or stops a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="enabled">True to start, false to stop the livestream.</param>
  Task SetEnabled(Guid id, bool enabled);

  /// <summary>
  /// Stores or removes the credentials for sending to a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="hash">Salted hash of the credentials or null to remove them.</param>
  Task SetPushSecretHash(Guid id, string? hash);
}
