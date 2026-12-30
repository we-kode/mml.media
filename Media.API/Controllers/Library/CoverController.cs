using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Library;
using Media.API.Extensions;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Library;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers.Library;

/// <summary>
/// Manages the covers, which records can use and which are the default of uploaded records without cover.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
public class CoverController(ICoverRepository repository, ICoverService service, IConfiguration configuration) : ControllerBase
{
  /// <summary>
  /// Loads a list of covers, newest first.
  /// </summary>
  /// <param name="filter">Text, which must be part of the name or of the artist or album of a record with the cover.</param>
  /// <param name="reference">Only covers, which are the default of this genre, artist or album, are returned if set.</param>
  /// <param name="unassigned">Only covers, which are neither used nor a default, are returned if set.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of chunk to be loaded.</param>
  [HttpGet]
  [RequirePermission(Permissions.Covers.View, Permissions.Records.Edit, Permissions.Records.Upload)]
  public Covers List([FromQuery] string? filter, [FromQuery] LibraryReference reference, [FromQuery] bool unassigned = false, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    return repository.List(filter, unassigned, reference, skip, take);
  }

  /// <summary>
  /// Loads a cover.
  /// </summary>
  /// <param name="id">Id of the cover.</param>
  /// <response code="404">If the cover does not exist.</response>
  [HttpGet("{id:guid}")]
  [RequirePermission(Permissions.Covers.View)]
  public ActionResult<Cover> Get(Guid id)
  {
    var cover = repository.Get([id]).FirstOrDefault();
    return cover == null ? NotFound() : cover;
  }

  /// <summary>
  /// Adds a cover.
  /// </summary>
  /// <param name="request">The cover.</param>
  /// <response code="400">If the image is no JPEG or PNG image or larger than `Records:MaxCoverSizeMb`.</response>
  /// <response code="409">If the library contains the image already. The answer contains this cover.</response>
  [HttpPost]
  [RequirePermission(Permissions.Covers.Create)]
  public async Task<IActionResult> Create([FromBody] CoverRequest request)
  {
    return request.Data is { Length: > 0 } data && data.IsValidCover(configuration.MaxCoverSize())
      ? this.ToResult(await service.Create(data, request.ToChange()).ConfigureAwait(false))
      : BadRequest();
  }

  /// <summary>
  /// Changes a cover. A new image replaces the old one in all records.
  /// </summary>
  /// <param name="id">Id of the cover.</param>
  /// <param name="request">The changed cover.</param>
  /// <response code="400">If the image is no JPEG or PNG image or larger than `Records:MaxCoverSizeMb`.</response>
  /// <response code="404">If the cover does not exist.</response>
  /// <response code="409">If another cover has the image already. The answer contains this cover.</response>
  [HttpPost("{id:guid}")]
  [RequirePermission(Permissions.Covers.Edit)]
  public async Task<IActionResult> Update(Guid id, [FromBody] CoverRequest request)
  {
    var data = request.Data ?? [];
    return data.Length == 0 || data.IsValidCover(configuration.MaxCoverSize())
      ? this.ToResult(await service.Update(id, data, request.ToChange()).ConfigureAwait(false))
      : BadRequest();
  }

  /// <summary>
  /// Replaces a cover in all records by another one and deletes it.
  /// </summary>
  /// <param name="id">Id of the cover to be replaced.</param>
  /// <param name="targetId">Id of the remaining cover.</param>
  /// <response code="404">If one of the covers does not exist.</response>
  [HttpPost("{id:guid}/merge/{targetId:guid}")]
  [RequirePermission(Permissions.Covers.Edit)]
  public async Task<IActionResult> Merge(Guid id, Guid targetId) => this.ToResult(await service.Merge(id, targetId).ConfigureAwait(false));

  /// <summary>
  /// Deletes covers, which are neither used by a record nor a default.
  /// </summary>
  /// <param name="ids">Ids of the covers.</param>
  /// <response code="409">If at least one cover is still used. Nothing is deleted and the answer contains the used covers.</response>
  [HttpPost("deleteList")]
  [RequirePermission(Permissions.Covers.Delete)]
  public async Task<IActionResult> DeleteList([FromBody] IList<Guid> ids) => this.ToResult(await service.Delete([.. ids.Distinct()]).ConfigureAwait(false));
}
