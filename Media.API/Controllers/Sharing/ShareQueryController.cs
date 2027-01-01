using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Sharing;
using Media.API.Services.Sharing;
using Media.Application.Contracts.Repositories.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Media.API.Controllers.Sharing;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
[RequireApproval]
public class ShareQueryController(IShareQueryRepository repository) : ControllerBase
{
  /// <summary>
  /// Returns a short token for the filters of a search, so the search can be shared with a short link.
  /// </summary>
  /// <param name="search">The filters of the search.</param>
  /// <response code="400">If the filters are empty or contain more than 1000 values or values longer than 500 characters.</response>
  [HttpPost]
  public async Task<ActionResult<ShareQueryResponse>> Create([FromBody] ShareSearch search)
  {
    var canonical = search.ToCanonical();
    if (canonical == null)
    {
      return BadRequest();
    }

    var json = JsonSerializer.Serialize(canonical);
    var token = await repository.GetOrCreate(ShareTokens.Hash(json), json, ShareTokens.Create(12), DateTime.UtcNow).ConfigureAwait(false);
    return new ShareQueryResponse(token);
  }

  /// <summary>
  /// Returns the filters of a shared search.
  /// </summary>
  /// <param name="token">The token of the link.</param>
  /// <response code="404">If the token is unknown or was not used for a long time.</response>
  [HttpGet("{token}")]
  public ActionResult<ShareSearch> Get(string token)
  {
    var json = repository.Find(token, DateTime.UtcNow);
    try
    {
      return json == null ? NotFound() : JsonSerializer.Deserialize<ShareSearch>(json)!;
    }
    catch (JsonException)
    {
      return NotFound();
    }
  }
}
