using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts;
using Media.API.Contracts.Backup;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Media.API.Controllers.Backup;

/// <summary>
/// Manages the backup of records to a folder, e.g. on a network drive.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
public class BackupController(IBackupService backupService, IBackupRepository backupRepository, IRecordBackupService recordBackups, IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Returns the state of the backup and what is asked for new uploads. Size and free space are only returned to admins, who may change the
  /// backup settings.
  /// </summary>
  [HttpGet("status")]
  [RequirePermission(Permissions.Records.View, Permissions.Records.Upload, Permissions.Settings.Backup)]
  public async Task<BackupStatusResponse> Status()
  {
    var status = await backupService.Status().ConfigureAwait(false);
    var settings = backupService.Settings();
    var showsUsage = await HttpContext.HasPermission(authClient, Permissions.Settings.Backup);
    var isSetUp = backupService.ConnectedDrive != null && status.State != BackupTargetState.NotConfigured;
    var counts = isSetUp ? await backupRepository.Counts().ConfigureAwait(false) : new BackupCounts(0, 0, null);
    return new BackupStatusResponse
    {
      State = status.State,
      IsSetUp = isSetUp,
      TotalBytes = showsUsage ? status.TotalBytes : null,
      FreeBytes = showsUsage ? status.FreeBytes : null,
      UsesSession = settings.Rule.Uses(BackupPartType.Session),
      UsesSessionName = settings.Rule.Uses(BackupPartType.SessionName),
      Waiting = counts.Waiting,
      Problems = counts.Problems,
      IsDelayed = status.State != BackupTargetState.Connected && counts.WaitingSince < DateTime.UtcNow.AddDays(-1),
    };
  }

  /// <summary>
  /// Returns the number of the next session of a day.
  /// </summary>
  /// <param name="date">The day.</param>
  [HttpGet("session")]
  [RequirePermission(Permissions.Records.Upload)]
  public Task<int> NextSession([FromQuery] DateOnly date) => backupRepository.NextSession(date);

  /// <summary>
  /// Connects the mounted folder, checks that files can be written and returns its state.
  /// </summary>
  /// <param name="replace">Whether another folder than the connected one is accepted.</param>
  [HttpPost("connect")]
  [RequirePermission(Permissions.Settings.Backup)]
  public Task<BackupTargetStatus> Connect([FromQuery] bool replace = false) => backupService.Connect(replace);

  /// <summary>
  /// Stops the backup. Files and links are kept, so it goes on after the folder is connected again.
  /// </summary>
  [HttpPost("disconnect")]
  [RequirePermission(Permissions.Settings.Backup)]
  public IActionResult Disconnect()
  {
    backupService.Disconnect();
    return Ok();
  }

  /// <summary>
  /// Returns the settings of the backup.
  /// </summary>
  [HttpGet("settings")]
  [RequirePermission(Permissions.Settings.Backup)]
  public BackupSettings Settings() => backupService.Settings();

  /// <summary>
  /// Saves the settings of the backup. Existing files are not renamed.
  /// </summary>
  /// <param name="settings">The settings.</param>
  /// <response code="400">If the rule for the names is not valid.</response>
  [HttpPost("settings")]
  [RequirePermission(Permissions.Settings.Backup)]
  public IActionResult Save([FromBody] BackupSettings settings) => backupService.Save(settings) ? Ok() : BadRequest();

  /// <summary>
  /// Returns the path a record gets in the backup.
  /// </summary>
  /// <param name="request">The values of the record and the rule.</param>
  /// <response code="400">If the rule for the names is not valid.</response>
  [HttpPost("preview")]
  [RequirePermission(Permissions.Settings.Backup, Permissions.Records.Backup)]
  public ActionResult<BackupPreviewResponse> Preview([FromBody] BackupPreviewRequest request)
  {
    var rule = request.Rule ?? backupService.Settings().Rule;
    return rule.IsValid() ? new BackupPreviewResponse(rule.CreatePath(request.Values), rule.HasSimilarNames()) : BadRequest();
  }

  /// <summary>
  /// Returns the folders and MP3 files of a folder of the backup.
  /// </summary>
  /// <param name="path">Path of the folder, empty for the backup folder itself.</param>
  /// <response code="404">If the folder does not exist or is not allowed.</response>
  /// <response code="503">If the backup folder is not available.</response>
  [HttpGet("browse")]
  [RequirePermission(Permissions.Records.Backup)]
  public Task<IActionResult> Browse([FromQuery] string? path = null) => WhenAvailable(async () =>
    await recordBackups.Browse(path ?? string.Empty).ConfigureAwait(false) is { } entries ? Ok(entries) : NotFound());

  /// <summary>
  /// Returns the backup of a record.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <response code="404">If the record does not exist.</response>
  [HttpGet("records/{id:guid}")]
  [RequirePermission(Permissions.Records.View)]
  public async Task<ActionResult<BackupDetails>> GetRecord(Guid id) =>
    await recordBackups.Get(id).ConfigureAwait(false) is { } details ? details : NotFound();

  /// <summary>
  /// Backs records up, which have no backup yet.
  /// </summary>
  /// <param name="request">The records.</param>
  [HttpPost("records")]
  [RequirePermission(Permissions.Records.Backup)]
  public async Task<IActionResult> CreateRecords([FromBody] ItemsRequest request)
  {
    await recordBackups.Create(request.Items).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Backs a record up to a new file or links it to an existing one, whose tags are replaced.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="request">The file.</param>
  /// <response code="400">If the path is not allowed.</response>
  /// <response code="404">If the record or the existing file does not exist.</response>
  /// <response code="409">If the path is used or the record is backed up already.</response>
  /// <response code="503">If the backup folder is not available.</response>
  [HttpPost("records/{id:guid}")]
  [RequirePermission(Permissions.Records.Backup)]
  public Task<IActionResult> LinkRecord(Guid id, [FromBody] BackupLinkRequest request) => WhenAvailable(async () =>
    Result(await (request.Existing ? recordBackups.Link(id, request.Path) : recordBackups.Create(id, request.Path)).ConfigureAwait(false)));

  /// <summary>
  /// Removes the link of a record to its file, which is kept.
  /// </summary>
  /// <param name="id">The record.</param>
  [HttpDelete("records/{id:guid}")]
  [RequirePermission(Permissions.Records.Backup)]
  public async Task<IActionResult> UnlinkRecord(Guid id)
  {
    await recordBackups.Unlink(id).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Writes the file of a record again. A missing file is created and the tags of a file changed by someone else are replaced.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <response code="404">If the record has no backup.</response>
  [HttpPost("records/{id:guid}/retry")]
  [RequirePermission(Permissions.Records.Backup)]
  public async Task<IActionResult> RetryRecord(Guid id) => Result(await recordBackups.Retry(id).ConfigureAwait(false));

  /// <summary>
  /// Moves the file of a record to the path of the current rule.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <response code="404">If the record has no written file.</response>
  [HttpPost("records/{id:guid}/rename")]
  [RequirePermission(Permissions.Records.Backup)]
  public async Task<IActionResult> RenameRecord(Guid id) => Result(await recordBackups.Rename(id).ConfigureAwait(false));

  private StatusCodeResult Result(BackupLinkResult result) => result switch
  {
    BackupLinkResult.Saved => Ok(),
    BackupLinkResult.NotFound => NotFound(),
    BackupLinkResult.Conflict => Conflict(),
    _ => BadRequest(),
  };

  private async Task<IActionResult> WhenAvailable(Func<Task<IActionResult>> action)
  {
    try
    {
      return await action().ConfigureAwait(false);
    }
    catch (UnauthorizedAccessException)
    {
      return BadRequest();
    }
    catch (IOException)
    {
      return StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
  }
}
