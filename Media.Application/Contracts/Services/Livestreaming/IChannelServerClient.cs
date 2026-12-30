using Media.Application.Models.Livestreaming;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Loads the channels of a channel server.
/// </summary>
public interface IChannelServerClient
{
  /// <summary>
  /// Loads one chunk of the channels from <c>GET {url}/api/v1/channels?filter=&amp;skip=&amp;take=</c>.
  /// </summary>
  /// <param name="url">Base address of the channel server.</param>
  /// <param name="apiKey">Api key of the instance or null, if the instance needs none.</param>
  /// <param name="filter">Text the name of the channels contains or null for all channels.</param>
  /// <param name="skip">Number of channels to skip.</param>
  /// <param name="take">Largest number of channels to load.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The channels or an error code of <see cref="Constants.Livestreaming.LivestreamErrors"/>.</returns>
  Task<(LivestreamChannels? Channels, string? Error)> List(string url, string? apiKey, string? filter, int skip, int take, CancellationToken cancellationToken = default);
}
