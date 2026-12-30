using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Validates the source of a livestream, before it is stored or connected.
/// </summary>
public interface ILivestreamSourceValidator
{
  /// <summary>
  /// Validates the source settings of the source type and that a pulled source does not point to the server or an internal service.
  /// </summary>
  /// <param name="type">The source type.</param>
  /// <param name="source">The source settings without credentials.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>An error code of <see cref="Constants.Livestreaming.LivestreamErrors"/> or null, if the source is valid.</returns>
  Task<string?> Validate(LivestreamSourceType type, LivestreamSource source, CancellationToken cancellationToken = default);

  /// <summary>
  /// Returns whether sources may use the host: it is not denied by the host lists and all its addresses are allowed.
  /// A host, which can not be resolved, is allowed when it is stored, because the source may be offline.
  /// </summary>
  /// <param name="host">The host name or address.</param>
  /// <param name="cancellationToken">Cancels the name resolution.</param>
  /// <returns>True, if sources may use the host.</returns>
  Task<bool> IsAllowedHost(string host, CancellationToken cancellationToken = default);
}
