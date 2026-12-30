using Media.API.Contracts.Livestreaming;
using Media.API.HostedServices;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Reads and changes livestreams and applies the changes to the running channels.
/// </summary>
public class LivestreamService(
  ILivestreamRepository repository,
  ILivestreamSourceValidator validator,
  IAudioDevices audioDevices,
  IChannelServerClient channelClient,
  ILivestreamReconciler reconciler,
  LiveChannelManager channels,
  LivestreamSourceTester tester,
  LivestreamSourceChanges changes,
  IMediaMtxClient mediaMtx)
{
  /// <summary>
  /// Returns whether the livestream exists.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public bool Exists(Guid id) => repository.Exists(id);

  /// <summary>
  /// Returns whether the livestream is in one of the groups.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="groups">Ids of the groups.</param>
  public bool IsInGroup(Guid id, IList<Guid> groups) => repository.IsInGroup(id, groups);

  /// <summary>
  /// Returns the stored livestream or null for a new one.
  /// </summary>
  /// <param name="id">Id of the livestream or null.</param>
  public LivestreamSettings? Find(Guid? id) => id.HasValue ? repository.Load(id.Value) : null;

  /// <summary>
  /// Returns the ports for RTMP and SRT, which are null while switched off or while the media server is not reachable.
  /// </summary>
  /// <param name="cancellationToken">Cancels the request.</param>
  public async Task<MediaMtxIngestPorts> IngestPorts(CancellationToken cancellationToken)
  {
    try
    {
      return await mediaMtx.IngestPorts(cancellationToken).ConfigureAwait(false);
    }
    catch (HttpRequestException)
    {
      return new MediaMtxIngestPorts(null, null);
    }
  }

  /// <summary>
  /// Loads a chunk of the livestreams with their current state, for admins with the numbers of listeners.
  /// </summary>
  /// <param name="filter">Text the title contains.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="excludedGroups">Groups of the client whose livestreams are hidden.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  public Livestreams List(string? filter, ClientScope scope, IEnumerable<Guid> excludedGroups, int skip, int take)
  {
    var livestreams = repository.List(filter, scope.FilterByGroups, scope.Groups.Except(excludedGroups).ToList(), skip, take);
    foreach (var livestream in livestreams.Items)
    {
      var status = reconciler.Status(livestream.RecordId);
      livestream.State = status.State;
      livestream.Listeners = scope.IsAdmin ? status.Listeners : null;
      livestream.FallbackListeners = scope.IsAdmin ? status.FallbackListeners : null;
    }

    return livestreams;
  }

  /// <summary>
  /// Loads a livestream with its settings and its current state for admins.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public LivestreamSettings GetSettings(Guid id)
  {
    var settings = repository.Load(id);
    var status = reconciler.Status(id);
    var publisher = channels.Publisher(id);
    settings.State = status.State;
    settings.Listeners = status.Listeners;
    settings.FallbackListeners = status.FallbackListeners;
    settings.Restarts = publisher?.RestartsToday ?? 0;
    settings.LastError = publisher?.LastError;
    return settings;
  }

  /// <summary>
  /// Loads the fields of a livestream, which clients may see.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public Livestream Get(Guid id)
  {
    var settings = repository.Load(id);
    return new Livestream { RecordId = settings.RecordId, Title = settings.Title, Kind = settings.Kind, State = reconciler.Status(id).State };
  }

  /// <summary>
  /// Creates or changes a livestream.
  /// </summary>
  /// <param name="request">The requested change.</param>
  /// <param name="existing">The stored livestream or null for a new one.</param>
  /// <param name="cancellationToken">Cancels the validation of the source.</param>
  /// <returns>The id of the livestream or the error code, if the source is invalid.</returns>
  public async Task<(Guid Id, string? Error)> Save(LivestreamChangeRequest request, LivestreamSettings? existing, CancellationToken cancellationToken)
  {
    var id = request.RecordId ?? Guid.NewGuid();
    var (change, error) = await ReadChange(request, existing, cancellationToken).ConfigureAwait(false);
    if (change == null)
    {
      return (id, error);
    }

    await repository.Update(new LivestreamSettings
    {
      RecordId = id,
      Title = request.Title,
      SourceType = change.Type,
      Source = change.Source,
      Enabled = existing?.Enabled ?? true,
      Kind = change.Type.IsAudioOnly() ? LivestreamKind.Audio : request.Kind ?? existing?.Kind ?? LivestreamKind.Audio,
      Migrated = change.Migrated,
      Groups = request.Groups,
    }, changes.ProtectedSecret(request, existing, change)).ConfigureAwait(false);
    await ApplyChanges().ConfigureAwait(false);
    return (id, null);
  }

  /// <summary>
  /// Checks whether the source of a change can be reached with its credentials and sends a supported format.
  /// </summary>
  /// <param name="request">The requested change.</param>
  /// <param name="existing">The stored livestream or null for a new one.</param>
  /// <param name="cancellationToken">Cancels the check.</param>
  /// <returns>The result or the error code, if the source is invalid.</returns>
  public async Task<(LivestreamTestResult? Result, string? Error)> Test(LivestreamChangeRequest request, LivestreamSettings? existing, CancellationToken cancellationToken)
  {
    var (change, error) = await ReadChange(request, existing, cancellationToken).ConfigureAwait(false);
    return change == null
      ? (null, error)
      : (await tester.Test(change.Type, change.Source, changes.Secret(request, existing, change), cancellationToken).ConfigureAwait(false), null);
  }

  /// <summary>
  /// Starts or stops a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <param name="enabled">Whether clients can listen.</param>
  public async Task SetEnabled(Guid id, bool enabled)
  {
    await repository.SetEnabled(id, enabled).ConfigureAwait(false);
    await ApplyChanges().ConfigureAwait(false);
  }

  /// <summary>
  /// Deletes livestreams.
  /// </summary>
  /// <param name="ids">Ids of the livestreams.</param>
  public async Task Delete(IEnumerable<Guid> ids)
  {
    foreach (var id in ids)
    {
      await repository.Delete(id).ConfigureAwait(false);
    }

    await ApplyChanges().ConfigureAwait(false);
  }

  /// <summary>
  /// Assigns livestreams to groups.
  /// </summary>
  /// <param name="items">Ids of the livestreams.</param>
  /// <param name="initGroups">The groups before the change.</param>
  /// <param name="groups">The groups after the change.</param>
  public void Assign(List<Guid> items, List<Guid> initGroups, List<Guid> groups)
  {
    repository.Assign(items, initGroups, groups);
    reconciler.Trigger();
  }

  /// <summary>
  /// Returns the groups, to which all or some of the livestreams are assigned.
  /// </summary>
  /// <param name="items">Ids of the livestreams.</param>
  public Groups GetAssignedGroups(List<Guid> items) => repository.GetAssignedGroups(items);

  /// <summary>
  /// Creates new credentials for encoders, which send to the livestream. Former credentials stop working.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The credentials or null, if the source type does not receive from encoders.</returns>
  public async Task<PushCredentialsResponse?> CreatePushCredentials(Guid id)
  {
    if (!repository.Load(id).SourceType.IsPush())
    {
      return null;
    }

    var password = LivestreamPushSecret.Generate();
    await repository.SetPushSecretHash(id, LivestreamPushSecret.Hash(password)).ConfigureAwait(false);
    return new PushCredentialsResponse(LivestreamPushSecret.Username, password);
  }

  /// <summary>
  /// Removes the credentials for sending to a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public Task RemovePushCredentials(Guid id) => repository.SetPushSecretHash(id, null);

  /// <summary>
  /// Removes the stored credentials of the source.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public async Task RemoveSecret(Guid id)
  {
    await repository.RemoveProtectedSecret(id).ConfigureAwait(false);
    await ApplyChanges().ConfigureAwait(false);
  }

  /// <summary>
  /// Loads the sound card inputs of the server or the sources of its sound server.
  /// </summary>
  /// <param name="virtual">Whether the sources of virtual sound cards are loaded.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public async Task<IList<AudioDevice>> Devices(bool @virtual, CancellationToken cancellationToken) =>
    @virtual ? await audioDevices.ListVirtual(cancellationToken).ConfigureAwait(false) : audioDevices.List();

  /// <summary>
  /// Returns the error code of the address of a channel server or null, if it is valid and allowed.
  /// </summary>
  /// <param name="url">The address.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public Task<string?> ValidateChannelServer(string url, CancellationToken cancellationToken) =>
    validator.Validate(LivestreamSourceType.WebRtcPull, new LivestreamSource { Url = url }, cancellationToken);

  /// <summary>
  /// Loads a chunk of the channels of a channel server.
  /// </summary>
  /// <param name="url">The address.</param>
  /// <param name="apiKey">The api key or null to use the stored one of the livestream.</param>
  /// <param name="id">Id of the livestream or null for a new one.</param>
  /// <param name="filter">Text the name of the channels contains.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk, at most <see cref="List.Take"/>.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The channels or the error code.</returns>
  public Task<(LivestreamChannels? Channels, string? Error)> Channels(string url, string? apiKey, Guid? id, string? filter, int skip, int take, CancellationToken cancellationToken) =>
    channelClient.List(url, string.IsNullOrEmpty(apiKey) ? changes.StoredApiKey(id, url) : apiKey, filter, Math.Max(skip, 0), Math.Clamp(take, 1, Application.Constants.List.Take), cancellationToken);

  private async Task<(LivestreamSourceChange? Change, string? Error)> ReadChange(LivestreamChangeRequest request, LivestreamSettings? existing, CancellationToken cancellationToken)
  {
    if (changes.Read(request, existing) is not { } change)
    {
      return (null, LivestreamErrors.InvalidUrl);
    }

    var error = await validator.Validate(change.Type, change.Source, cancellationToken).ConfigureAwait(false);
    return error == null ? (change, null) : (null, error);
  }

  private async Task ApplyChanges()
  {
    await channels.StopChanged().ConfigureAwait(false);
    reconciler.Trigger();
  }
}
