using Media.Application.Models;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services;

/// <summary>
/// Loads the channels of an ecg stream instance.
/// </summary>
public interface IEcgChannelClient
{
  /// <summary>
  /// Loads one chunk of the channels from <c>GET {url}/api/v1/channels?filter=&amp;skip=&amp;take=</c>.
  /// </summary>
  /// <param name="url">Base address of the ecg stream instance.</param>
  /// <param name="apiKey">Api key of the instance or null, if the instance needs none.</param>
  /// <param name="filter">Text the name of the channels contains or null for all channels.</param>
  /// <param name="skip">Number of channels to skip.</param>
  /// <param name="take">Largest number of channels to load.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The channels or an error code of <see cref="Constants.LivestreamErrors"/>.</returns>
  Task<(EcgChannels? Channels, string? Error)> List(string url, string? apiKey, string? filter, int skip, int take, CancellationToken cancellationToken = default);
}
