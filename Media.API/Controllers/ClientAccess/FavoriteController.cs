using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Media.Application.Types.ClientAccess;
using Media.DBContext.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FavoriteEntries = Media.Application.Models.ClientAccess.FavoriteEntries;
using FavoriteLists = Media.Application.Models.ClientAccess.FavoriteLists;

namespace Media.API.Controllers.ClientAccess;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
[EnableRateLimiting(RateLimits.Favorites)]
public class FavoriteController(IFavoriteRepository repository) : ControllerBase
{
  /// <summary>
  /// Largest number of changes in one request.
  /// </summary>
  public const int MaxChanges = 500;

  /// <summary>
  /// Largest number of lists or entries loaded at once.
  /// </summary>
  public const int MaxTake = 500;

  private string ClientId => User.FindFirst("sub")?.Value ?? throw new UnauthorizedAccessException();

  /// <summary>
  /// Returns the state of the favorites of the requesting client.
  /// </summary>
  [HttpGet("state")]
  [Authorize(Policy = Roles.Client)]
  public FavoriteStateResponse State()
  {
    return new FavoriteStateResponse(repository.TransferRevision(ClientId));
  }

  /// <summary>
  /// Applies changes of the favorites of the requesting client in the given order. Applying the same changes again has no further effect.
  /// Too long names and titles are shortened, entries of unknown lists are ignored. New lists and entries beyond the limits of a client
  /// (1000 lists and 50000 entries) are ignored and reported in the response, removals are always applied.
  /// </summary>
  /// <param name="request">The changes.</param>
  /// <response code="400">If no or too many changes are sent or a change misses required values.</response>
  [HttpPost("changes")]
  [Authorize(Policy = Roles.Client)]
  public async Task<ActionResult<FavoriteStateResponse>> Changes([FromBody] FavoriteChangesRequest request)
  {
    var changes = Normalize(request.Changes);
    if (changes == null)
    {
      return BadRequest();
    }

    var clientId = ClientId;
    var limitReached = await repository.Apply(clientId, changes).ConfigureAwait(false);
    return new FavoriteStateResponse(repository.TransferRevision(clientId), limitReached);
  }

  /// <summary>
  /// Loads a chunk of the favorite lists of the requesting client ordered by name.
  /// </summary>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk to be loaded.</param>
  [HttpGet]
  [Authorize(Policy = Roles.Client)]
  public FavoriteLists Lists([FromQuery] int skip = List.Skip, [FromQuery] int take = List.Take)
  {
    return repository.Lists(ClientId, Math.Max(skip, 0), Math.Clamp(take, 1, MaxTake));
  }

  /// <summary>
  /// Loads a chunk of the entries of a favorite list of the requesting client.
  /// </summary>
  /// <param name="id">Id of the list.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk to be loaded.</param>
  /// <response code="404">If the client has no such list.</response>
  [HttpGet("{id:guid}/entries")]
  [Authorize(Policy = Roles.Client)]
  public ActionResult<FavoriteEntries> Entries(Guid id, [FromQuery] int skip = List.Skip, [FromQuery] int take = List.Take)
  {
    var entries = repository.Entries(ClientId, id, Math.Max(skip, 0), Math.Clamp(take, 1, MaxTake));
    return entries == null ? NotFound() : entries;
  }

  /// <summary>
  /// Deletes all favorites of the requesting client from the server. The favorites on the device are not affected.
  /// </summary>
  [HttpDelete]
  [Authorize(Policy = Roles.Client)]
  [EnableRateLimiting(RateLimits.FavoritesReset)]
  public async Task<IActionResult> DeleteAll()
  {
    await repository.DeleteAll(ClientId).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Copies the favorites of one client to another client, e.g. when a device is replaced. Lists with the same name are merged.
  /// </summary>
  /// <param name="request">Source and target client.</param>
  /// <response code="400">If a client id is missing or both are the same.</response>
  [HttpPost("transfer")]
  [RequirePermission(Permissions.Clients.Register)]
  [DisableRateLimiting]
  public async Task<IActionResult> Transfer([FromBody] ClientTransferRequest request)
  {
    if (string.IsNullOrWhiteSpace(request.SourceClientId) || string.IsNullOrWhiteSpace(request.TargetClientId) || request.SourceClientId == request.TargetClientId)
    {
      return BadRequest();
    }

    await repository.Transfer(request.SourceClientId, request.TargetClientId).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Returns the changes with shortened names and titles, or null if the changes are invalid.
  /// </summary>
  /// <param name="changes">The changes to be checked.</param>
  public static IList<FavoriteChange>? Normalize(IList<FavoriteChange>? changes)
  {
    if (changes == null || changes.Count == 0 || changes.Count > MaxChanges)
    {
      return null;
    }

    foreach (var change in changes)
    {
      var valid = change.ListId != Guid.Empty && change.Type switch
      {
        FavoriteChangeType.UpsertList => !string.IsNullOrWhiteSpace(change.Name),
        FavoriteChangeType.DeleteList => true,
        FavoriteChangeType.AddEntry => change.RecordId is Guid id && id != Guid.Empty
          && !string.IsNullOrWhiteSpace(change.Checksum) && change.Checksum.Length <= FavoriteLimits.Checksum,
        FavoriteChangeType.RemoveEntry => change.RecordId is Guid id && id != Guid.Empty,
        _ => false,
      };
      if (!valid)
      {
        return null;
      }

      change.Name = Shorten(change.Name?.Trim(), FavoriteLimits.Name);
      change.Title = Shorten(change.Title, FavoriteLimits.Title);
    }

    return [.. changes];
  }

  private static string? Shorten(string? value, int length) => value == null || value.Length <= length ? value : value[..length];
}
