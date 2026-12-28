using Media.API.Authorization;
using Media.Application.Constants;
using Asp.Versioning;
using Media.API.Contracts;
using Media.API.Extensions;
using Media.API.Services;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Application.Constants.Roles.Admin)]
public class UploadController(IIndexService indexService, IAudioInspector audioInspector, IGroupRepository groupRepository, IAuthorizationClient authClient, IRecordValidator recordValidator, ILogger<UploadController> logger) : ControllerBase
{
  /// <summary>
  /// Uploads one file to the tmp folder. The maximum file size is limited by the reverse proxy.
  /// </summary>
  /// <response code="400">If wrong or no file is uploaded or its tags are invalid. The answer contains the error code.</response>
  /// <response code="403">If other groups than the default groups are passed without the permission to assign groups.</response>
  /// <response code="500">If error on uploading file.</response>
  [HttpPost()]
  [DisableRequestSizeLimit]
  [RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
  [RequirePermission(Permissions.Records.Upload)]
  public async Task<IActionResult> Post()
  {
    try
    {
      var file = Request.Form.Files[0];
      var groups = Request.Form["Groups"].OfType<string>().Select(Guid.Parse).ToList();
      if (groups.Except(groupRepository.GetDefaultGroups() ?? []).Any() && !await HttpContext.HasPermission(authClient, Permissions.Records.AssignGroups))
      {
        return Forbid();
      }

      var pathToSave = Path.Combine("/tmp/records");
      Directory.CreateDirectory(pathToSave);

      if (file.Length > 0)
      {

        using var readStream = file.OpenReadStream();
        var isMp3 = audioInspector.IsMp3(readStream);
        readStream.Close();

        if (!isMp3)
        {
          return BadRequest(RecordErrors.Format);
        }

        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == "..")
        {
          return BadRequest("INVALID_FILE_NAME");
        }

        var fullPath = Path.Combine(pathToSave, fileName);
        using (var stream = new FileStream(fullPath, FileMode.Create))
        {
          file.CopyTo(stream);
        }

        if (recordValidator.ValidateFile(fullPath) is { } error)
        {
          System.IO.File.Delete(fullPath);
          return BadRequest(error);
        }

        // index file and extract metadata from it.
        _ = Index(fileName, DateTime.Parse(Request.Form["LastModifiedDate"]!), groups);

        return Ok();
      }
      else
      {
        return BadRequest("INVALID_FILE_EMPTY");
      }
    }
    catch (Exception)
    {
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

  private async Task Index(string fileName, DateTime modifiedAt, List<Guid> groups)
  {
    try
    {
      await indexService.IndexFile(fileName, modifiedAt, groups).ConfigureAwait(false);
    }
    catch (Exception e)
    {
      logger.LogError(e, "Uploaded file '{FileName}' could not be indexed.", string.Concat(fileName.Where(c => !char.IsControl(c))));
    }
  }
}
