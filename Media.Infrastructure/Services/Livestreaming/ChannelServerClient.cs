using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Livestreaming;

/// <summary>
/// Loads the channels of a channel server. The client never follows redirects and only connects to addresses allowed for livestream sources.
/// </summary>
public class ChannelServerClient(HttpClient client) : IChannelServerClient
{
  /// <summary>
  /// Creates the handler of the http client.
  /// </summary>
  /// <param name="validator">Decides which addresses may be connected.</param>
  /// <returns><see cref="SocketsHttpHandler"/></returns>
  public static SocketsHttpHandler CreateHandler(LivestreamSourceValidator validator) => new()
  {
    AllowAutoRedirect = false,
    UseCookies = false,
    ConnectTimeout = TimeSpan.FromSeconds(5),
    ConnectCallback = (context, cancellationToken) => AllowedAddressConnector.Connect(context, validator.IsAllowedAddress, cancellationToken),
  };

  public async Task<(LivestreamChannels? Channels, string? Error)> List(string url, string? apiKey, string? filter, int skip, int take, CancellationToken cancellationToken = default)
  {
    var query = $"api/v1/channels?filter={Uri.EscapeDataString(filter ?? string.Empty)}&skip={skip}&take={take}";
    using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(url.TrimEnd('/') + "/"), query));
    if (!string.IsNullOrEmpty(apiKey))
    {
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    try
    {
      using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
      if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
      {
        return (null, LivestreamErrors.SourceUnauthorized);
      }

      if (!response.IsSuccessStatusCode)
      {
        return (null, LivestreamErrors.InvalidResponse);
      }

      var channels = await response.Content.ReadFromJsonAsync<LivestreamChannels>(cancellationToken).ConfigureAwait(false);
      return channels?.Items == null || channels.TotalCount < 0 || channels.Items.Count > take || channels.Items.Any(c => string.IsNullOrEmpty(c.Id))
        ? (null, LivestreamErrors.InvalidResponse)
        : (channels, null);
    }
    catch (Exception e) when (e is JsonException or NotSupportedException)
    {
      return (null, LivestreamErrors.InvalidResponse);
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
    {
      return (null, LivestreamErrors.SourceUnreachable);
    }
  }
}
