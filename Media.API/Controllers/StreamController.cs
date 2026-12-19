using Asp.Versioning;
using Media.Application.Constants;
using Media.Application.Contracts.Services;
using Media.API.Extensions;
using Media.API.Services;
using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Threading.Tasks;

namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class StreamController(IRecordRepository repository, IAuthorizationClient authClient, ISemanticSearch semanticSearch) : ControllerBase
{

  /// <summary>
  /// Streams the given record.
  /// </summary>
  /// <param name="id">Record to be streamed.</param>
  /// <returns>Stream of the given record.</returns>
  /// <response code="404">If record does not exist.</response>
  /// <response code="403">If record is not in group of client.</response>
  [HttpGet("{id:Guid}")]
  [HttpGet("{id:Guid}.mp3")]
  public async Task<IActionResult> Get(Guid id)
  {
    if (await HttpContext.IsAdminWithout(authClient, Permissions.Records.View))
    {
      return Forbid();
    }

    if (!repository.Exists(id))
    {
      return NotFound();
    }

    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    if (!isAdmin && !repository.IsInGroup(id, clientGroups))
    {
      return Forbid();
    }

    var stream = repository.StreamRecord(id);
    return File(stream.Stream, stream.MimeType, true);
  }

  /// <summary>
  /// Returns the next record id in filtered list. 
  /// If repeat is not set, than no id will be returned when record is the last element in list.
  /// In other case the first element will be returned.
  /// If shuffle is set, a random record will be returned.
  /// </summary>
  /// <param name="id">Id of actual playing record.</param>
  /// <param name="tagFilter">The <see cref="Contracts.TagFilter"/> set on the request.</param>
  /// <param name="filter">The title filter set on the request.</param>
  /// <param name="repeat">True, if the records should play endless.</param>
  /// <param name="shuffle">True, if a random record should be loaded next.</param>
  /// <returns><see cref="Guid" /> or null if no next record exists.</returns>
  [HttpPost("next/{id:Guid}")]
  public async Task<ActionResult<Record?>> Next(Guid id, [FromBody] Contracts.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] bool? repeat, [FromQuery] bool? shuffle)
  {
    if (await HttpContext.IsAdminWithout(authClient, Permissions.Records.View))
    {
      return Forbid();
    }

    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var filterModel = tagFilter.Map();
    filterModel.SemanticMatches = await semanticSearch.Matches(filter);
    return repository.Next(id, filter, filterModel, !isAdmin, clientGroups, repeat ?? false, shuffle ?? false);
  }

  /// <summary>
  /// Returns the previous record id in filtered list. 
  /// If repeat is not set, than no record will be returned when record is the first element in list.
  /// In other case the last element will be returned.
  /// </summary>
  /// <param name="id">Id of actual playing record.</param>
  /// <param name="tagFilter">The <see cref="Contracts.TagFilter"/> set on the request.</param>
  /// <param name="filter">The title filter set on the request.</param>
  /// <param name="repeat">True, if the records should play endless.</param>
  /// <returns><see cref="Guid" /> or null if no previous record exists.</returns>
  [HttpPost("previous/{id:Guid}")]
  public async Task<ActionResult<Record?>> Previous(Guid id, [FromBody] Contracts.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] bool? repeat)
  {
    if (await HttpContext.IsAdminWithout(authClient, Permissions.Records.View))
    {
      return Forbid();
    }

    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var filterModel = tagFilter.Map();
    filterModel.SemanticMatches = await semanticSearch.Matches(filter);
    return repository.Previous(id, filter, filterModel, !isAdmin, clientGroups, repeat ?? false);
  }

}
