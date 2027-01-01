using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Recordings;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Constants.Recordings;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers.Recordings;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Application.Constants.Roles.Admin)]
public class UploadController(IUploadService uploadService, IRecordValidator recordValidator, IGroupRepository groupRepository, IAuthorizationClient authClient, IConfiguration configuration, ILogger<UploadController> logger) : ControllerBase
{
  /// <summary>
  /// Returns the file extensions, which can be uploaded, without dot.
  /// </summary>
  [HttpGet("formats")]
  [RequirePermission(Permissions.Records.Upload)]
  public IReadOnlyList<string> Formats() => AudioFormats.Extensions;

  /// <summary>
  /// Uploads one file to the tmp folder. The maximum file size is limited by the reverse proxy. The optional form field `Tags` contains the
  /// metadata as json, which replace the tags of the file, and the optional form file `Cover` a new cover. The optional form field `Backup`
  /// contains json with the session and its name and backs the record up, if a backup folder is connected.
  /// </summary>
  /// <response code="400">If wrong or no file is uploaded or its tags are invalid. The answer contains the error code.</response>
  /// <response code="403">If other groups than the default groups are passed without the permission to assign groups.</response>
  /// <response code="409">If metadata are passed for a file, which is already part of the library.</response>
  /// <response code="500">If error on uploading file.</response>
  [HttpPost()]
  [DisableRequestSizeLimit]
  [RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
  [RequirePermission(Permissions.Records.Upload)]
  public async Task<IActionResult> Post()
  {
    try
    {
      var groups = Request.Form.UploadGroups();
      if (groups.Except(groupRepository.GetDefaultGroups() ?? []).Any() && !await HttpContext.HasPermission(authClient, Permissions.Records.AssignGroups))
      {
        return Forbid();
      }

      var (tags, error) = await Request.Form.UploadTags(configuration.MaxCoverSize(), HttpContext.RequestAborted).ConfigureAwait(false);
      if (!Request.Form.UploadBackup().IsValid)
      {
        error = RecordErrors.InvalidTags;
      }

      if (error == null)
      {
        var file = Request.Form.UploadFile();
        using var content = file.Content;
        error = await uploadService.Upload(file, groups, tags, HttpContext.RequestAborted).ConfigureAwait(false);
      }

      return error switch
      {
        null => Ok(),
        RecordErrors.Exists => Conflict(),
        _ => BadRequest(error),
      };
    }
    catch (Exception e)
    {
      logger.LogError(e, "Uploading a file failed.");
      return StatusCode(500);
    }
  }

  /// <summary>
  /// Returns which missing tags of a file are added after its upload, so files without them can be uploaded although the tags are required.
  /// </summary>
  /// <param name="request">The tags of the file.</param>
  [HttpPost("defaults")]
  [RequirePermission(Permissions.Records.Upload)]
  public UploadDefaults Defaults([FromBody] UploadDefaultsRequest request) => recordValidator.Defaults(request.Genre, request.Artist, request.Album);
}
