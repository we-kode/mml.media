using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Sharing;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.API.Services.Sharing;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Controllers.Sharing;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class ShareController(
  ShareService shares,
  IShareRuleRepository ruleRepository,
  IShareLinkRepository linkRepository,
  ISettingRepository settingRepository,
  IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Returns how many of the requested records and folder records the requester is allowed to share.
  /// </summary>
  /// <param name="request">Records and folders to be checked.</param>
  /// <response code="400">If nothing was requested.</response>
  [HttpPost("check")]
  [RequireAdminPermission(Permissions.Share.Create)]
  public async Task<ActionResult<ShareCheckResponse>> Check([FromBody] ShareRequest request)
  {
    return shares.Check(request, await HttpContext.ClientScope(authClient)) is { } result ? result : BadRequest();
  }

  /// <summary>
  /// Returns true, if the requester is allowed to share at least some records.
  /// </summary>
  [HttpGet("capability")]
  public async Task<bool> Capability()
  {
    return HttpContext.IsAdmin()
      ? await HttpContext.HasPermission(authClient, Permissions.Share.Create)
      : ruleRepository.HasRules(await HttpContext.ClientGroups(authClient));
  }

  /// <summary>
  /// Returns the settings, which control the links of clients.
  /// </summary>
  [HttpGet("settings")]
  public ShareSettings GetSettings()
  {
    return settingRepository.LoadShareSettings();
  }

  /// <summary>
  /// Saves the settings, which control the links of clients and how long shared searches are kept.
  /// </summary>
  /// <param name="settings">The settings.</param>
  [HttpPost("settings")]
  [RequirePermission(Permissions.Settings.Share)]
  public IActionResult SaveSettings([FromBody] ShareSettingsRequest settings)
  {
    settingRepository.SaveShareSettings(settings.Map());
    return Ok();
  }

  /// <summary>
  /// Creates a link, to download and optionally listen to the given records without login. Records the requester must not share are skipped.
  /// </summary>
  /// <param name="request">Records and folders to be shared.</param>
  /// <response code="400">If nothing to share was requested, more records than allowed per link can be shared or the validity is invalid.</response>
  /// <response code="403">If the requester must not share any of the records.</response>
  [HttpPost]
  [RequireAdminPermission(Permissions.Share.Create)]
  public async Task<ActionResult<ShareResponse>> Create([FromBody] ShareRequest request)
  {
    var (link, forbidden) = await shares.Create(request, await HttpContext.ClientScope(authClient), Subject()).ConfigureAwait(false);
    return link != null ? link : forbidden ? Forbid() : BadRequest();
  }

  /// <summary>
  /// Returns the active links of the requester.
  /// </summary>
  [HttpGet("links")]
  [RequireAdminPermission(Permissions.Share.Create)]
  public async Task<ActionResult<IList<ShareLinkInfo>>> GetLinks()
  {
    return Ok(linkRepository.GetActive(Subject(), DateTime.UtcNow));
  }

  /// <summary>
  /// Deletes a link of the requester, so it can not be used anymore.
  /// </summary>
  /// <param name="id">Id of the link.</param>
  /// <response code="404">If the requester has no link with this id.</response>
  [HttpDelete("{id:guid}")]
  [RequireAdminPermission(Permissions.Share.Create)]
  public async Task<IActionResult> DeleteLink(Guid id)
  {
    return await linkRepository.Delete(id, Subject()).ConfigureAwait(false) ? Ok() : NotFound();
  }

  private string Subject()
  {
    return HttpContext.User.FindFirst("sub")?.Value ?? string.Empty;
  }
}
