using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Models;
using Media.Application.Models.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Controllers.Library;

[ApiController]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class GenreController(IGenreRepository genresRepository, IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Loads a list of genres.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of genres</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Genres"/></returns>
  [HttpGet("genres")]
  public async Task<Genres> GetGenres([FromQuery] string? filter, [FromQuery] int skip = List.Skip, [FromQuery] int take = List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return genresRepository.List(filter, !isAdmin, clientGroups, skip, take);
  }

  /// <summary>
  /// Loads a list of common genres.
  /// </summary>
  /// <returns><see cref="Genres"/></returns>
  [HttpGet("commonGenres")]
  public async Task<Genres> GetCommonGenres()
  {
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return genresRepository.ListCommon(clientGroups);
  }

  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpGet("bitrates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public GenreBitrates Bitrates()
  {
    return genresRepository.Bitrates();
  }

  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpPost("bitrates")]
  [RequirePermission(Permissions.Settings.Compression)]
  public async Task<IActionResult> Bitrates([FromBody] List<GenreBitrate> bitrates)
  {
    await genresRepository.UpdateBitrates(bitrates);
    return Ok();
  }

  /// <summary>
  /// Removes one bitrate.
  /// </summary>
  [HttpDelete("bitrate/{genreId:Guid}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [RequirePermission(Permissions.Settings.Compression)]
  public IActionResult Bitrate(Guid genreId)
  {
    if (!genresRepository.Exists(genreId))
    {
      return NotFound();
    }

    genresRepository.DeleteBitrate(genreId);
    return Ok();
  }
}
