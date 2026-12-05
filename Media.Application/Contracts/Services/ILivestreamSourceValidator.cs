using Media.Application.Models;
using Media.Application.Types;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services;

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
  /// <returns>An error code of <see cref="Constants.LivestreamErrors"/> or null, if the source is valid.</returns>
  Task<string?> Validate(LivestreamSourceType type, LivestreamSource source, CancellationToken cancellationToken = default);
}
