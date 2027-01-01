using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.ClientAccess;

/// <summary>
/// Validates access tokens of admins and clients outside of a request to the api.
/// </summary>
public interface IAccessTokenValidator
{
  /// <summary>
  /// Validates the access token like the authentication of the api.
  /// </summary>
  /// <param name="token">The access token.</param>
  /// <param name="cancellationToken">Cancels the validation.</param>
  /// <returns>The user of the token or null, if the token is invalid or expired.</returns>
  Task<ClaimsPrincipal?> Validate(string token, CancellationToken cancellationToken = default);
}
