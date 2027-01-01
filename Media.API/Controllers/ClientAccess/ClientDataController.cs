using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Messaging;
using Media.Application.Contracts.Repositories.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Linq;

namespace Media.API.Controllers.ClientAccess;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
[EnableRateLimiting(RateLimits.ClientData)]
[RequireApproval]
public class ClientDataController(
  IFavoriteRepository favorites,
  IClientSettingsRepository settings,
  IShareLinkRepository shareLinks,
  INotificationRepository notifications) : ControllerBase
{
  /// <summary>
  /// Returns a copy of the personal data the media service stores about the requesting client.
  /// </summary>
  /// <response code="429">If the client requested its data too often.</response>
  [HttpGet]
  [ProducesResponseType(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
  public ClientDataResponse Get()
  {
    var clientId = User.FindFirst("sub")?.Value ?? throw new UnauthorizedAccessException();
    return new ClientDataResponse(
      [.. favorites.Export(clientId).Select(list => new ClientDataFavoriteList(list.Name, list.Entries))],
      settings.Load(clientId).Payload,
      shareLinks.GetActive(clientId, DateTime.UtcNow),
      [.. notifications.AddressedTo(clientId).Select(n => new ClientDataNotification(n.Title, n.ValidFrom, n.ValidTo))]);
  }
}
