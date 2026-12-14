using Asp.Versioning;
using Media.API.Contracts;
using Media.API.Extensions;
using Media.API.HostedServices;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Options;
using Media.Application.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class LivestreamController(
  ILivestreamRepository repository,
  IAuthorizationClient authClient,
  ILivestreamSecretProtector protector,
  ILivestreamSourceValidator validator,
  IAudioDevices audioDevices,
  IChannelServerClient channelClient,
  ILivestreamReconciler reconciler,
  LiveChannelManager channels,
  LivestreamSourceTester tester,
  IMediaMtxClient mediaMtx) : ControllerBase
{
  /// <summary>
  /// Tells clients, that the server plays livestreams with WebRTC and HLS and where. Servers before 4.1.0 answer with 404.
  /// Admins also receive in <c>ingest</c> the paths, at which encoders send with WHIP and like to Icecast, and the ports for RTMP and SRT,
  /// which are null while switched off or while the media server is not reachable.
  /// </summary>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The paths for playing livestreams.</returns>
  [HttpGet("capabilities")]
  public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
  {
    if (!HttpContext.IsAdmin())
    {
      return Ok(new { whep = LivestreamPaths.Whep, hls = LivestreamPaths.Hls });
    }

    MediaMtxIngestPorts ports;
    try
    {
      ports = await mediaMtx.IngestPorts(cancellationToken).ConfigureAwait(false);
    }
    catch (HttpRequestException)
    {
      ports = new MediaMtxIngestPorts(null, null);
    }

    return Ok(new
    {
      whep = LivestreamPaths.Whep,
      hls = LivestreamPaths.Hls,
      ingest = new { whip = LivestreamPaths.Whip, icecast = LivestreamPaths.Icecast, rtmp = ports.Rtmp, srt = ports.Srt },
    });
  }

  /// <summary>
  /// Loads a list of existing livestreams with their current state. Admins also receive the numbers of listeners.
  /// </summary>
  /// <param name="filter">Filter request to filter the list</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Records"/></returns>
  [HttpPost("list")]
  public async Task<Livestreams> List([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var livestreams = repository.List(filter, !isAdmin, clientGroups, skip, take);
    foreach (var livestream in livestreams.Items)
    {
      var status = reconciler.Status(livestream.RecordId);
      livestream.State = status.State;
      livestream.Listeners = isAdmin ? status.Listeners : null;
      livestream.FallbackListeners = isAdmin ? status.FallbackListeners : null;
    }

    return livestreams;
  }

  /// <summary>
  /// Deletes a list of existing livestream.
  /// </summary>
  /// <param name="ids">ids of the livestreams to be removed.</param>
  [HttpPost("deleteList")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> DeleteList([FromBody] IList<Guid> ids)
  {
    foreach (var id in ids)
    {
      await repository.Delete(id).ConfigureAwait(false);
    }

    await channels.StopChanged().ConfigureAwait(false);
    reconciler.Trigger();
    return Ok();
  }

  /// <summary>
  /// Assigns livestreams to multiple groups.
  /// </summary>
  /// <param name="request">Livestreams to be assigned.</param>
  [HttpPost("assign")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult Assign([FromBody] AssignmentRequest request)
  {
    repository.Assign(request.Items, request.InitGroups, request.Groups);
    reconciler.Trigger();
    return Ok();
  }

  /// <summary>
  /// Loads selected groups
  /// </summary>
  /// <param name="ids">ids of the items to load groups from.</param>
  [HttpPost("assignedGroups")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public Groups AssignedGroups([FromBody] List<Guid> items)
  {
    return repository.GetAssignedGroups(items);
  }


  /// <summary>
  /// Loads one existing livestream. Admins receive the full <see cref="LivestreamSettings"/>, clients only the public <see cref="Livestream"/> fields of a livestream in one of their groups.
  /// </summary>
  /// <param name="id">id of the livestream to be loaded.</param>
  /// <returns><see cref="LivestreamSettings"/> for admins, <see cref="Livestream"/> for clients.</returns>
  /// <response code="404">If livestream does not exist.</response>
  /// <response code="403">If livestream is not in group of client.</response>
  [HttpGet("{id:Guid}")]
  [ProducesResponseType<LivestreamSettings>(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status403Forbidden)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<IActionResult> Get(Guid id)
  {
    if (!repository.Exists(id))
    {
      return NotFound();
    }

    var settings = repository.Load(id);
    var status = reconciler.Status(id);
    if (HttpContext.IsAdmin())
    {
      var publisher = channels.Publisher(id);
      settings.State = status.State;
      settings.Listeners = status.Listeners;
      settings.FallbackListeners = status.FallbackListeners;
      settings.Restarts = publisher?.RestartsToday ?? 0;
      settings.LastError = publisher?.LastError;
      return Ok(settings);
    }

    var clientGroups = await HttpContext.ClientGroups(authClient);
    if (!repository.IsInGroup(id, clientGroups))
    {
      return Forbid();
    }

    return Ok(new Livestream { RecordId = settings.RecordId, Title = settings.Title, Kind = settings.Kind, State = status.State });
  }

  /// <summary>
  /// Creates or changes a livestream. Credentials are stored encrypted and never returned.
  /// Admin apps without source types send only <see cref="LivestreamChangeRequest.Url"/>, which creates an internet radio source.
  /// </summary>
  /// <param name="request">New livestream to store.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The id of the livestream in <c>recordId</c>.</returns>
  /// <response code="400">If the source is invalid. The response contains the error code.</response>
  /// <response code="404">If livestream does not exists.</response>
  [HttpPost()]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> Post([FromBody] LivestreamChangeRequest request, CancellationToken cancellationToken)
  {
    if (request.RecordId.HasValue && !repository.Exists(request.RecordId.Value))
    {
      return NotFound();
    }

    var existing = request.RecordId.HasValue ? repository.Load(request.RecordId.Value) : null;
    var change = ToSource(request, existing);
    if (change == null)
    {
      return Error(LivestreamErrors.InvalidUrl);
    }

    var (type, source, secret, migrated) = change.Value;
    var error = await validator.Validate(type, source, cancellationToken).ConfigureAwait(false);
    if (error != null)
    {
      return Error(error);
    }

    var storedSecret = StoredSecret(request, existing, type, source);
    if (type.IsPull() && !secret.IsEmpty)
    {
      storedSecret = protector.Protect(Merge(secret, storedSecret == null ? null : protector.Unprotect(storedSecret)));
    }

    var id = request.RecordId ?? Guid.NewGuid();
    await repository.Update(new LivestreamSettings
    {
      RecordId = id,
      Title = request.Title,
      SourceType = type,
      Source = source,
      Enabled = existing?.Enabled ?? true,
      Kind = type.IsLocal() ? LivestreamKind.Audio : request.Kind ?? existing?.Kind ?? LivestreamKind.Audio,
      Migrated = migrated,
      Groups = request.Groups,
    }, type.IsPull() ? storedSecret : null).ConfigureAwait(false);
    await channels.StopChanged().ConfigureAwait(false);
    reconciler.Trigger();
    return Ok(new { recordId = id });
  }

  /// <summary>
  /// Starts a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <response code="404">If livestream does not exist.</response>
  [HttpPost("{id:Guid}/start")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public Task<IActionResult> Start(Guid id) => SetEnabled(id, true);

  /// <summary>
  /// Stops a livestream, e.g. for maintenance. Clients can not listen until it is started again.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <response code="404">If livestream does not exist.</response>
  [HttpPost("{id:Guid}/stop")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public Task<IActionResult> Stop(Guid id) => SetEnabled(id, false);

  /// <summary>
  /// Creates new credentials for encoders, which send to the livestream. Former credentials stop working.
  /// The password is only returned once and stored as salted hash.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <response code="400">If the source type does not receive from encoders.</response>
  /// <response code="404">If livestream does not exist.</response>
  [HttpPost("{id:Guid}/pushCredentials")]
  [ProducesResponseType<PushCredentialsResponse>(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> PushCredentials(Guid id)
  {
    if (!repository.Exists(id))
    {
      return NotFound();
    }

    if (!repository.Load(id).SourceType.IsPush())
    {
      return Error(LivestreamErrors.NoPushSource);
    }

    var password = LivestreamPushSecret.Generate();
    await repository.SetPushSecretHash(id, LivestreamPushSecret.Hash(password)).ConfigureAwait(false);
    return Ok(new PushCredentialsResponse(LivestreamPushSecret.Username, password));
  }

  /// <summary>
  /// Removes the credentials for sending to a livestream. Encoders can not send until new credentials are created.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <response code="404">If livestream does not exist.</response>
  [HttpDelete("{id:Guid}/pushCredentials")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> RemovePushCredentials(Guid id)
  {
    if (!repository.Exists(id))
    {
      return NotFound();
    }

    await repository.SetPushSecretHash(id, null).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Loads the sound card inputs of the server.
  /// </summary>
  /// <returns>The inputs or an empty list, if no sound card is passed into the container.</returns>
  [HttpGet("devices")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IList<AudioDevice> Devices() => audioDevices.List();

  /// <summary>
  /// Loads one chunk of the channels of a channel server.
  /// </summary>
  /// <param name="request">Address and api key of the instance.</param>
  /// <param name="filter">Text the name of the channels contains.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk, at most <see cref="Application.Constants.List.Take"/>.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <response code="400">If the address is invalid or not allowed.</response>
  /// <response code="502">If the instance is not reachable, rejects the api key or answers unexpected. The response contains the error code.</response>
  [HttpPost("channels")]
  [ProducesResponseType<LivestreamChannels>(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status502BadGateway)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> Channels(
    [FromBody] LivestreamChannelsRequest request,
    [FromQuery] string? filter,
    [FromQuery] int skip = Application.Constants.List.Skip,
    [FromQuery] int take = Application.Constants.List.Take,
    CancellationToken cancellationToken = default)
  {
    var url = request.Url.Trim();
    var error = await validator.Validate(LivestreamSourceType.WebRtcPull, new LivestreamSource { Url = url }, cancellationToken).ConfigureAwait(false);
    if (error != null)
    {
      return Error(error);
    }

    var apiKey = request.ApiKey;
    if (string.IsNullOrEmpty(apiKey) && request.RecordId.HasValue && repository.Exists(request.RecordId.Value))
    {
      var settings = repository.Load(request.RecordId.Value);
      var stored = repository.LoadProtectedSecret(settings.RecordId);
      apiKey = settings.SourceType == LivestreamSourceType.ChannelServer && stored != null && SameHost(settings.Source.Url, url)
        ? protector.Unprotect(stored)?.Token
        : null;
    }

    var (channels, loadError) = await channelClient.List(url, apiKey, filter, Math.Max(skip, 0), Math.Clamp(take, 1, Application.Constants.List.Take), cancellationToken).ConfigureAwait(false);
    return loadError == null ? Ok(channels) : Error(loadError, StatusCodes.Status502BadGateway);
  }

  /// <summary>
  /// Checks within 10 seconds, whether a source can be reached with its credentials and sends a supported format. Empty credentials use the stored
  /// credentials of the livestream, if the source type and host are unchanged.
  /// </summary>
  /// <param name="request">The source to check, like when it is stored.</param>
  /// <param name="cancellationToken">Cancels the check.</param>
  /// <returns>The error code or null in <c>code</c>, if the source works.</returns>
  /// <response code="400">If the source is invalid. The response contains the error code.</response>
  /// <response code="404">If livestream does not exists.</response>
  [HttpPost("test")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> Test([FromBody] LivestreamChangeRequest request, CancellationToken cancellationToken)
  {
    if (request.RecordId.HasValue && !repository.Exists(request.RecordId.Value))
    {
      return NotFound();
    }

    var existing = request.RecordId.HasValue ? repository.Load(request.RecordId.Value) : null;
    if (ToSource(request, existing) is not var (type, source, secret, _))
    {
      return Error(LivestreamErrors.InvalidUrl);
    }

    var error = await validator.Validate(type, source, cancellationToken).ConfigureAwait(false);
    if (error != null)
    {
      return Error(error);
    }

    var stored = StoredSecret(request, existing, type, source);
    var code = await tester.Test(type, source, Merge(secret, stored == null ? null : protector.Unprotect(stored)), cancellationToken).ConfigureAwait(false);
    return Ok(new { code });
  }

  private string? StoredSecret(LivestreamChangeRequest request, LivestreamSettings? existing, LivestreamSourceType type, LivestreamSource source) =>
    !request.RemoveSecret && existing != null && existing.SourceType == type && SameHost(existing.Source.Url, source.Url)
      ? repository.LoadProtectedSecret(existing.RecordId)
      : null;

  private static LivestreamSecret Merge(LivestreamSecret secret, LivestreamSecret? current) => new()
  {
    Username = Coalesce(secret.Username, current?.Username),
    Password = Coalesce(secret.Password, current?.Password),
    Token = Coalesce(secret.Token, current?.Token),
    Query = Coalesce(secret.Query, current?.Query),
  };

  private async Task<IActionResult> SetEnabled(Guid id, bool enabled)
  {
    if (!repository.Exists(id))
    {
      return NotFound();
    }

    await repository.SetEnabled(id, enabled).ConfigureAwait(false);
    await channels.StopChanged().ConfigureAwait(false);
    reconciler.Trigger();
    return Ok();
  }

  private static (LivestreamSourceType Type, LivestreamSource Source, LivestreamSecret Secret, bool Migrated)? ToSource(LivestreamChangeRequest request, LivestreamSettings? existing)
  {
    if (request.SourceType == null)
    {
      if (string.IsNullOrWhiteSpace(request.Url))
      {
        return existing == null ? null : (existing.SourceType, existing.Source, new LivestreamSecret(), existing.Migrated);
      }

      var split = LivestreamSourceExtensions.SplitCredentials(request.Url);
      if (split == null)
      {
        return null;
      }

      split.Value.Source.OnDemand = true;
      return (LivestreamSourceType.HttpPull, split.Value.Source, split.Value.Secret, true);
    }

    var type = request.SourceType.Value;
    var requested = request.Source ?? new LivestreamSource();
    var secret = request.Secret ?? new LivestreamSecret();
    var source = new LivestreamSource();
    if (type.IsLocal())
    {
      source.Device = requested.Device?.Trim();
      source.Inputs = requested.Inputs;
    }
    else if (type.IsPull())
    {
      var split = LivestreamSourceExtensions.SplitCredentials(requested.Url);
      if (split == null)
      {
        return null;
      }

      source = split.Value.Source;
      source.OnDemand = requested.OnDemand;
      source.Channel = type == LivestreamSourceType.ChannelServer ? requested.Channel?.Trim() : null;
      source.HeaderName = string.IsNullOrWhiteSpace(requested.HeaderName) ? null : requested.HeaderName.Trim();
      source.QueryName = string.IsNullOrWhiteSpace(requested.QueryName) ? null : requested.QueryName.Trim();
      secret.Username = Coalesce(secret.Username, split.Value.Secret.Username);
      secret.Password = Coalesce(secret.Password, split.Value.Secret.Password);
      secret.Token = Coalesce(secret.Token, split.Value.Secret.Token);
      secret.Query = Coalesce(secret.Query, split.Value.Secret.Query);
    }

    return (type, source, secret, false);
  }

  private static string? Coalesce(string? value, string? fallback) => string.IsNullOrEmpty(value) ? fallback : value;

  private static bool SameHost(string? first, string? second) =>
    Uri.TryCreate(first, UriKind.Absolute, out var a) && Uri.TryCreate(second, UriKind.Absolute, out var b)
    && Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

  private static ObjectResult Error(string code, int status = StatusCodes.Status400BadRequest) => new(new { code }) { StatusCode = status };
}
