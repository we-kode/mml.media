using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Models.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Controllers.Recordings;

/// <summary>
/// Endpoints of older apps below the records, which moved to own controllers.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[ControllerName("Record")]
[Route("api/v{version:apiVersion}/media/Record")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class LegacyRecordController(
  IArtistRepository artistsRepository,
  IGenreRepository genresRepository,
  IAlbumRepository albumsRepository,
  ILanguageRepository languageRepository,
  IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpGet("bitrates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrates endpoint")]
  public GenreBitrates Bitrates()
  {
    return genresRepository.Bitrates();
  }

  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpPost("bitrates")]
  [RequirePermission(Permissions.Settings.Compression)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrates endpoint")]
  public async Task<IActionResult> Bitrates([FromBody] List<GenreBitrate> bitrates)
  {
    await genresRepository.UpdateBitrates(bitrates).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Removes one bitrate.
  /// </summary>
  [HttpDelete("bitrate/{genreId:Guid}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [RequirePermission(Permissions.Settings.Compression)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrate/{id} endpoint")]
  public IActionResult Bitrate(Guid genreId)
  {
    if (!genresRepository.Exists(genreId))
    {
      return NotFound();
    }

    genresRepository.DeleteBitrate(genreId);
    return Ok();
  }

  /// <summary>
  /// Loads a list of artists.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of artists.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Artists"/></returns>
  [HttpGet("artists")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/artist/artists endpoint")]
  public async Task<Artists> GetArtists([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var scope = await HttpContext.ClientScope(authClient);
    return artistsRepository.List(filter, scope.FilterByGroups, scope.Groups, skip, take);
  }

  /// <summary>
  /// Loads a list of genres.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of genres</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Artists"/></returns>
  [HttpGet("genres")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/genres endpoint")]
  public async Task<Genres> GetGenres([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var scope = await HttpContext.ClientScope(authClient);
    return genresRepository.List(filter, scope.FilterByGroups, scope.Groups, skip, take);
  }

  /// <summary>
  /// Loads a list of albums.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of albums.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Albums"/></returns>
  [HttpGet("albums")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/album/albums endpoint")]
  public async Task<Albums> GetAlbums([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var scope = await HttpContext.ClientScope(authClient);
    return albumsRepository.List(filter, scope.FilterByGroups, scope.Groups, skip, take);
  }

  /// <summary>
  /// Loads a list of languages.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of albums.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Languages"/></returns>
  [HttpGet("languages")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/language/languages endpoint")]
  public async Task<Languages> GetLanguages([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var scope = await HttpContext.ClientScope(authClient);
    return languageRepository.ListLanguages(filter, scope.FilterByGroups, scope.Groups, skip, take);
  }
}
