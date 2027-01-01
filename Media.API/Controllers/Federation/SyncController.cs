using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Federation;
using Media.API.Extensions;
using Media.API.Filters;
using Media.Application.Constants;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers.Federation;

/// <summary>
/// Synchronization of records with partner instances.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
[TypeFilter(typeof(FederationExceptionFilter))]
public class SyncController(IRecordSyncService syncService) : ControllerBase
{
  /// <summary>
  /// The instance name of the running service.
  /// </summary>
  /// <returns>Instance name.</returns>
  [HttpGet("instance")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<string> GetInstance()
  {
    return Env.INSTANCE;
  }

  /// <summary>
  /// Sends the given own records to the selected or all linked partners with a matching outgoing rule, if they are not sent already.
  /// The given records are sent even if their synchronization was revoked, records of the folders are not.
  /// </summary>
  /// <param name="request">Records, folders and partners to synchronize.</param>
  /// <returns><see cref="SyncResult"/></returns>
  [HttpPost]
  [RequirePermission(Permissions.Records.Sync)]
  public async Task<ActionResult<SyncResult>> Synchronize([FromBody] SyncRequest request)
  {
    return await syncService.Synchronize(request.RecordIds, request.Folders.Select(folder => folder.Map()), request.PeerIds?.ToList()).ConfigureAwait(false);
  }

  /// <summary>
  /// Revokes the synchronization of the given own records with the selected or all linked partners. The records are removed
  /// on the partners, kept on this instance and not sent again until they are synchronized manually.
  /// </summary>
  /// <param name="request">Records, folders and partners to revoke the synchronization for.</param>
  /// <returns><see cref="SyncResult"/> with the number of queued removals.</returns>
  [HttpPost("revoke")]
  [RequirePermission(Permissions.Records.Sync)]
  public async Task<ActionResult<SyncResult>> Revoke([FromBody] SyncRequest request)
  {
    return await syncService.Revoke(request.RecordIds, request.Folders.Select(folder => folder.Map()), request.PeerIds?.ToList()).ConfigureAwait(false);
  }

  /// <summary>
  /// Loads the synchronization details of a record: the partners it was sent to or received from and the failed operations.
  /// </summary>
  /// <param name="recordId">Id of the record.</param>
  /// <returns><see cref="RecordSyncInfo"/></returns>
  [HttpGet("records/{recordId:guid}")]
  [RequirePermission(Permissions.Records.Sync, Permissions.Records.View)]
  public ActionResult<RecordSyncInfo> GetRecordSync(Guid recordId)
  {
    return syncService.Info(recordId);
  }
}
