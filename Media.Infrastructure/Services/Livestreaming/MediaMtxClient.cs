using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Livestreaming;

/// <summary>
/// Calls the internal control api of MediaMTX. The http client must have the api address as base address and send the api credentials.
/// </summary>
public class MediaMtxClient(HttpClient client) : IMediaMtxClient
{
  private const int PageSize = 500;

  public async Task<IList<MediaMtxPath>> ListPaths(CancellationToken cancellationToken = default) =>
    [.. (await ListPages("v3/paths/list", cancellationToken).ConfigureAwait(false)).Select(item => new MediaMtxPath(
      (string?)item["name"] ?? string.Empty,
      (bool?)item["available"] ?? (bool?)item["ready"] ?? false,
      [.. (item["readers"] as JsonArray ?? []).OfType<JsonNode>().Select(reader => new MediaMtxReader((string?)reader["type"] ?? string.Empty, (string?)reader["id"] ?? string.Empty))]))];

  public async Task<IList<string>> ListConfiguredPaths(CancellationToken cancellationToken = default) =>
    [.. (await ListPages("v3/config/paths/list", cancellationToken).ConfigureAwait(false)).Select(item => (string?)item["name"] ?? string.Empty)];

  public async Task<MediaMtxIngestPorts> IngestPorts(CancellationToken cancellationToken = default)
  {
    using var response = await client.GetAsync("v3/config/global/get", cancellationToken).ConfigureAwait(false);
    EnsureSuccess(response, "global");
    var config = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false);
    int? Port(string name) => (bool?)config?[name] == true
      && int.TryParse(((string?)config?[$"{name}Address"])?.Split(':')[^1], out var port) ? port : null;
    return new MediaMtxIngestPorts(Port("rtmp"), Port("srt"));
  }

  public async Task<JsonObject?> GetPath(string name, CancellationToken cancellationToken = default)
  {
    using var response = await client.GetAsync($"v3/config/paths/get/{name}", cancellationToken).ConfigureAwait(false);
    if (response.StatusCode == HttpStatusCode.NotFound)
    {
      return null;
    }

    EnsureSuccess(response, "get");
    return await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false);
  }

  public async Task SetPath(string name, JsonObject configuration, CancellationToken cancellationToken = default)
  {
    using var replace = await client.PostAsJsonAsync($"v3/config/paths/replace/{name}", configuration, cancellationToken).ConfigureAwait(false);
    if (replace.StatusCode != HttpStatusCode.NotFound)
    {
      EnsureSuccess(replace, "replace");
      return;
    }

    using var add = await client.PostAsJsonAsync($"v3/config/paths/add/{name}", configuration, cancellationToken).ConfigureAwait(false);
    EnsureSuccess(add, "add");
  }

  public async Task DeletePath(string name, CancellationToken cancellationToken = default)
  {
    using var response = await client.DeleteAsync($"v3/config/paths/delete/{name}", cancellationToken).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.NotFound)
    {
      EnsureSuccess(response, "delete");
    }
  }

  public async Task Kick(string type, string id, CancellationToken cancellationToken = default)
  {
    var sessions = type switch
    {
      MediaMtxReader.WebRtc => "webrtcsessions",
      MediaMtxReader.Hls => "hlssessions",
      _ => throw new ArgumentException($"Sessions of type {type} can not be kicked.", nameof(type)),
    };
    using var response = await client.PostAsync($"v3/{sessions}/kick/{Uri.EscapeDataString(id)}", null, cancellationToken).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.NotFound)
    {
      EnsureSuccess(response, "kick");
    }
  }

  private async Task<List<JsonNode>> ListPages(string path, CancellationToken cancellationToken)
  {
    var items = new List<JsonNode>();
    for (var page = 0; ; page++)
    {
      using var response = await client.GetAsync($"{path}?itemsPerPage={PageSize}&page={page}", cancellationToken).ConfigureAwait(false);
      EnsureSuccess(response, "list");
      var body = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false);
      items.AddRange((body?["items"] as JsonArray ?? []).OfType<JsonNode>());
      if (page + 1 >= ((int?)body?["pageCount"] ?? 1))
      {
        return items;
      }
    }
  }

  private static void EnsureSuccess(HttpResponseMessage response, string operation)
  {
    if (!response.IsSuccessStatusCode)
    {
      throw new HttpRequestException($"MediaMTX rejected the {operation} request with {(int)response.StatusCode}.", null, response.StatusCode);
    }
  }
}
