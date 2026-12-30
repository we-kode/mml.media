using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Library;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Library;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers.Library;

/// <summary>
/// Manages the genres, artists and albums of the records.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]/{type}")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
public class LibraryController(ILibraryRepository repository, ILibraryService service, IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Loads a list of genres, artists or albums with the number of their usages.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="filter">Text, which must be part of the name.</param>
  /// <param name="unassigned">Only entries, which are used nowhere, are returned if set.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of chunk to be loaded.</param>
  [HttpGet]
  [RequirePermission(Permissions.Genres.View, Permissions.Artists.View, Permissions.Albums.View)]
  public async Task<ActionResult<LibraryEntries>> List(LibraryType type, [FromQuery] string? filter, [FromQuery] bool unassigned = false, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    return await IsAllowed(type, Permissions.Genres.View, Permissions.Artists.View, Permissions.Albums.View)
      ? repository.List(type, filter, unassigned, skip, take)
      : Forbid();
  }

  /// <summary>
  /// Loads a genre, artist or album with the number of its usages.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="id">Id of the entry.</param>
  /// <response code="404">If the entry does not exist.</response>
  [HttpGet("{id:guid}")]
  [RequirePermission(Permissions.Genres.View, Permissions.Artists.View, Permissions.Albums.View)]
  public async Task<ActionResult<LibraryEntry>> Get(LibraryType type, Guid id)
  {
    if (!await IsAllowed(type, Permissions.Genres.View, Permissions.Artists.View, Permissions.Albums.View))
    {
      return Forbid();
    }

    var entry = repository.Get(type, [id]).FirstOrDefault();
    return entry == null ? NotFound() : entry;
  }

  /// <summary>
  /// Adds a genre, artist or album.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="request">The name.</param>
  /// <response code="409">If another entry has the name already. The answer contains this entry.</response>
  [HttpPost]
  [RequirePermission(Permissions.Genres.Create, Permissions.Artists.Create, Permissions.Albums.Create)]
  public async Task<IActionResult> Create(LibraryType type, [FromBody] LibraryChangeRequest request)
  {
    return await IsAllowed(type, Permissions.Genres.Create, Permissions.Artists.Create, Permissions.Albums.Create)
      ? this.ToResult(await service.Create(type, request.Name).ConfigureAwait(false))
      : Forbid();
  }

  /// <summary>
  /// Changes the name of a genre, artist or album in all records.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="id">Id of the entry.</param>
  /// <param name="request">The new name.</param>
  /// <response code="404">If the entry does not exist.</response>
  /// <response code="409">If another entry has the name already. The answer contains this entry.</response>
  [HttpPost("{id:guid}")]
  [RequirePermission(Permissions.Genres.Edit, Permissions.Artists.Edit, Permissions.Albums.Edit)]
  public async Task<IActionResult> Rename(LibraryType type, Guid id, [FromBody] LibraryChangeRequest request)
  {
    return await IsAllowed(type, Permissions.Genres.Edit, Permissions.Artists.Edit, Permissions.Albums.Edit)
      ? this.ToResult(await service.Rename(type, id, request.Name).ConfigureAwait(false))
      : Forbid();
  }

  /// <summary>
  /// Replaces a genre, artist or album in all records, rules and settings by another one and deletes it.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="id">Id of the entry to be replaced.</param>
  /// <param name="targetId">Id of the remaining entry.</param>
  /// <response code="404">If one of the entries does not exist.</response>
  [HttpPost("{id:guid}/merge/{targetId:guid}")]
  [RequirePermission(Permissions.Genres.Edit, Permissions.Artists.Edit, Permissions.Albums.Edit)]
  public async Task<IActionResult> Merge(LibraryType type, Guid id, Guid targetId)
  {
    return await IsAllowed(type, Permissions.Genres.Edit, Permissions.Artists.Edit, Permissions.Albums.Edit)
      ? this.ToResult(await service.Merge(type, id, targetId).ConfigureAwait(false))
      : Forbid();
  }

  /// <summary>
  /// Deletes genres, artists or albums, which are used nowhere.
  /// </summary>
  /// <param name="type">genres, artists or albums.</param>
  /// <param name="ids">Ids of the entries.</param>
  /// <response code="409">If at least one entry is still used. Nothing is deleted and the answer contains the used entries.</response>
  [HttpPost("deleteList")]
  [RequirePermission(Permissions.Genres.Delete, Permissions.Artists.Delete, Permissions.Albums.Delete)]
  public async Task<IActionResult> DeleteList(LibraryType type, [FromBody] IList<Guid> ids)
  {
    return await IsAllowed(type, Permissions.Genres.Delete, Permissions.Artists.Delete, Permissions.Albums.Delete)
      ? this.ToResult(await service.Delete(type, [.. ids.Distinct()]).ConfigureAwait(false))
      : Forbid();
  }

  // the attributes accept the permission of any type, here the permission of the requested type is required
  private Task<bool> IsAllowed(LibraryType type, string genres, string artists, string albums) => HttpContext.HasPermission(authClient, type switch
  {
    LibraryType.Genres => genres,
    LibraryType.Artists => artists,
    LibraryType.Albums => albums,
    _ => Permissions.FullAccess,
  });
}
