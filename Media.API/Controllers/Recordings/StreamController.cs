using Asp.Versioning;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.API.Services.Evaluation;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Recordings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Controllers.Recordings;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class StreamController(IRecordRepository repository, IAuthorizationClient authClient, ISemanticSearch semanticSearch, IRecordPeaksService peaks, PlayReportService reports) : ControllerBase
{

  /// <summary>
  /// Streams the given record.
  /// </summary>
  /// <param name="id">Record to be streamed.</param>
  /// <returns>Stream of the given record.</returns>
  /// <response code="404">If record does not exist.</response>
  /// <response code="403">If record is not in group of client.</response>
  [HttpGet("{id:Guid}")]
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
  /// Streams the given record to a player and counts the client as listener of the current hour, see <see cref="PlayReportService.Listened"/>.
  /// Downloads use <see cref="Get"/> and are not counted.
  /// </summary>
  /// <param name="id">Record to be played.</param>
  /// <returns>Stream of the given record.</returns>
  /// <response code="404">If record does not exist.</response>
  /// <response code="403">If record is not in group of client.</response>
  [HttpGet("{id:Guid}.mp3")]
  public async Task<IActionResult> Play(Guid id)
  {
    var result = await Get(id);
    var clientId = User.FindFirst("sub")?.Value;
    if (result is FileResult && !HttpContext.IsAdmin() && !string.IsNullOrEmpty(clientId))
    {
      reports.Listened(clientId, DateTime.UtcNow);
    }

    return result;
  }

  /// <summary>
  /// Returns the loudness peaks of the record, from which the apps draw its waveform: the highest loudness of each two seconds (at least 200 parts),
  /// from 0 to 255. They are measured on the first request and stored. An empty list means, that they could not be measured.
  /// </summary>
  /// <param name="id">Id of the record.</param>
  /// <param name="cancellationToken">Cancels the measuring.</param>
  /// <returns>The peaks.</returns>
  /// <response code="404">If record does not exist.</response>
  /// <response code="403">If record is not in group of client.</response>
  [HttpGet("{id:Guid}/peaks")]
  public async Task<ActionResult<int[]>> Peaks(Guid id, CancellationToken cancellationToken)
  {
    if (await HttpContext.IsAdminWithout(authClient, Permissions.Records.View))
    {
      return Forbid();
    }

    if (!repository.Exists(id))
    {
      return NotFound();
    }

    var clientGroups = await HttpContext.ClientGroups(authClient);
    if (!HttpContext.IsAdmin() && !repository.IsInGroup(id, clientGroups))
    {
      return Forbid();
    }

    return (await peaks.Get(id, cancellationToken)).Select(peak => (int)peak).ToArray();
  }

  /// <summary>
  /// Returns the next record id in filtered list. 
  /// If repeat is not set, than no id will be returned when record is the last element in list.
  /// In other case the first element will be returned.
  /// If shuffle is set, a random record will be returned.
  /// </summary>
  /// <param name="id">Id of actual playing record.</param>
  /// <param name="tagFilter">The <see cref="Contracts.Recordings.TagFilter"/> set on the request.</param>
  /// <param name="filter">The title filter set on the request.</param>
  /// <param name="repeat">True, if the records should play endless.</param>
  /// <param name="shuffle">True, if a random record should be loaded next.</param>
  /// <returns><see cref="Guid" /> or null if no next record exists.</returns>
  [HttpPost("next/{id:Guid}")]
  public async Task<ActionResult<Record?>> Next(Guid id, [FromBody] Contracts.Recordings.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] bool? repeat, [FromQuery] bool? shuffle)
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
  /// Returns the records that follow the given record in the filtered list, in the order next plays them.
  /// Shuffle is not supported, because random records can not be predicted.
  /// </summary>
  /// <param name="id">Id of actual playing record.</param>
  /// <param name="tagFilter">The <see cref="Contracts.Recordings.TagFilter"/> set on the request.</param>
  /// <param name="filter">The title filter set on the request.</param>
  /// <param name="repeat">True, if the list continues with the first record after the last one.</param>
  /// <param name="count">Maximum number of records, 1 to 50, 10 if not set.</param>
  /// <returns>The following records.</returns>
  [HttpPost("upcoming/{id:Guid}")]
  public async Task<ActionResult<IList<Record>>> Upcoming(Guid id, [FromBody] Contracts.Recordings.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] bool? repeat, [FromQuery] int? count)
  {
    if (await HttpContext.IsAdminWithout(authClient, Permissions.Records.View))
    {
      return Forbid();
    }

    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var filterModel = tagFilter.Map();
    filterModel.SemanticMatches = await semanticSearch.Matches(filter);
    return Ok(repository.Upcoming(id, filter, filterModel, !isAdmin, clientGroups, repeat ?? false, Math.Clamp(count ?? 10, 1, 50)));
  }

  /// <summary>
  /// Returns the previous record id in filtered list.
  /// If repeat is not set, than no record will be returned when record is the first element in list.
  /// In other case the last element will be returned.
  /// </summary>
  /// <param name="id">Id of actual playing record.</param>
  /// <param name="tagFilter">The <see cref="Contracts.Recordings.TagFilter"/> set on the request.</param>
  /// <param name="filter">The title filter set on the request.</param>
  /// <param name="repeat">True, if the records should play endless.</param>
  /// <returns><see cref="Guid" /> or null if no previous record exists.</returns>
  [HttpPost("previous/{id:Guid}")]
  public async Task<ActionResult<Record?>> Previous(Guid id, [FromBody] Contracts.Recordings.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] bool? repeat)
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
