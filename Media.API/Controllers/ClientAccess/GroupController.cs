using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Controllers.ClientAccess;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class GroupController(IGroupRepository repository, IAuthorizationClient authClient) : ControllerBase
{

  /// <summary>
  /// Loads a list of existing groups.
  /// </summary>
  /// <param name="filter">Filter to filter the list of groups.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of chunk to be loaded.</param>
  /// <returns><see cref="Groups"/></returns>
  [HttpGet()]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<Groups> List([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    return repository.List(filter, skip, take);
  }

  /// <summary>
  /// Loads the groups of the requesting client, ordered by name.
  /// </summary>
  /// <returns>The groups of the client.</returns>
  [HttpGet("mine")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public async Task<IList<Group>> Mine()
  {
    return repository.Get(await HttpContext.ClientGroups(authClient));
  }
}
