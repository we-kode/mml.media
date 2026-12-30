using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Media.API.Controllers.ClientAccess;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
[EnableRateLimiting(RateLimits.ClientSettings)]
public class ClientSettingsController(IClientSettingsRepository repository) : ControllerBase
{
  private string ClientId => User.FindFirst("sub")?.Value ?? throw new UnauthorizedAccessException();

  /// <summary>
  /// Returns the personal settings of the requesting client backed up on the server.
  /// </summary>
  [HttpGet]
  [Authorize(Policy = Roles.Client)]
  public ClientSettingsResponse Get()
  {
    var settings = repository.Load(ClientId);
    return new ClientSettingsResponse(settings.Payload, settings.TransferRevision);
  }

  /// <summary>
  /// Replaces the personal settings of the requesting client on the server.
  /// </summary>
  /// <param name="request">The settings and the transfer revision known by the client.</param>
  /// <response code="400">If the settings miss required values, exceed a limit or contain an empty category name.</response>
  /// <response code="413">If the request is larger than 64 KB.</response>
  /// <response code="409">If settings were transferred to the client in the meantime. The client has to load them first.</response>
  [HttpPut]
  [Authorize(Policy = Roles.Client)]
  [RequestSizeLimit(ClientSettingsLimits.RequestSize)]
  public async Task<IActionResult> Save([FromBody] ClientSettingsRequest request)
  {
    if (!IsValid(request.Payload))
    {
      return BadRequest();
    }

    return await repository.Save(ClientId, request.Payload, request.TransferRevision).ConfigureAwait(false) ? NoContent() : Conflict();
  }

  /// <summary>
  /// Deletes the personal settings of the requesting client from the server. The settings on the device are not affected.
  /// </summary>
  [HttpDelete]
  [Authorize(Policy = Roles.Client)]
  public async Task<IActionResult> Delete()
  {
    await repository.Delete(ClientId).ConfigureAwait(false);
    return NoContent();
  }

  /// <summary>
  /// Replaces the personal settings of one client with the settings of another client, e.g. when a device is replaced.
  /// Nothing changes, if the source has no settings on the server.
  /// </summary>
  /// <param name="request">Source and target client.</param>
  /// <response code="400">If a client id is missing or both are the same.</response>
  [HttpPost("transfer")]
  [RequirePermission(Permissions.Clients.Register)]
  [DisableRateLimiting]
  public async Task<IActionResult> Transfer([FromBody] ClientTransferRequest request)
  {
    if (string.IsNullOrWhiteSpace(request.SourceClientId) || string.IsNullOrWhiteSpace(request.TargetClientId) || request.SourceClientId == request.TargetClientId)
    {
      return BadRequest();
    }

    await repository.Transfer(request.SourceClientId, request.TargetClientId).ConfigureAwait(false);
    return NoContent();
  }

  /// <summary>
  /// Returns true, if all category names are filled and not too long and the settings do not exceed the size limit. Required values and
  /// the number of categories are checked with the annotations of <see cref="ClientSettingsPayload"/>.
  /// </summary>
  /// <param name="payload">The settings to be checked.</param>
  public static bool IsValid(ClientSettingsPayload payload)
  {
    return payload.Categories.TrueForAll(c => !string.IsNullOrWhiteSpace(c) && c.Length <= ClientSettingsLimits.CategoryLength)
      && JsonSerializer.SerializeToUtf8Bytes(payload, JsonSerializerOptions.Web).Length <= ClientSettingsLimits.Size;
  }
}
