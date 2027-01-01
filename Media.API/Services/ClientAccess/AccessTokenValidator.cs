using OpenIddict.Abstractions;
using OpenIddict.Validation;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.ClientAccess;

/// <summary>
/// Validates access tokens with the OpenIddict validation of the api.
/// </summary>
public class AccessTokenValidator(OpenIddictValidationService validation) : IAccessTokenValidator
{
  public async Task<ClaimsPrincipal?> Validate(string token, CancellationToken cancellationToken = default)
  {
    try
    {
      return await validation.ValidateAccessTokenAsync(token, cancellationToken).ConfigureAwait(false);
    }
    catch (OpenIddictExceptions.ProtocolException)
    {
      return null;
    }
  }
}
