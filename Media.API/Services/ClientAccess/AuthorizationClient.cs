using Media.API.Authorization;
using Media.Application.Models.ClientAccess;
using Messages.Events;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Rebus.Handlers;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.ClientAccess;

public class AuthorizationClient(HttpClient httpClient, IMemoryCache cache, IConfiguration configuration, ILogger<AuthorizationClient> logger) : IAuthorizationClient, IHandleMessages<ClientStateUpdated>, IHandleMessages<AdminPermissionsChanged>
{
  private const string PERMISSIONS_CACHE_KEY = "MML_ADMIN_PERMISSIONS_";
  private static readonly TimeSpan permissionsCacheDuration = TimeSpan.FromMinutes(1);
  private static readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web);
  private static CancellationTokenSource permissionsReset = new();
  private const string TOKEN_CACHE_KEY = "MML_IDENTITY_ACCESS_TOKEN";
  private static readonly TimeSpan tokenExpiryMargin = TimeSpan.FromSeconds(30);
  private const string CACHE_KEY = "MML_CLIENT_GROUPS_";
  private const string ADMIN_NOT_FOUND = "ADMIN_NOT_FOUND";
  private const string CLIENT_NOT_FOUND = "CLIENT_NOT_FOUND";

  public async Task<List<Guid>?> GetGroups(string clientId, bool cached = true) => (await GetAccess(clientId, cached))?.Groups;

  public async Task<ClientAccessState?> GetAccess(string clientId, bool cached = true)
  {
    if (cached && cache.TryGetValue($"{CACHE_KEY}{clientId}", out ClientAccessState? cachedAccess) && cachedAccess != null)
    {
      return cachedAccess;
    }

    using var result = await Get($"clientinfo/{Uri.EscapeDataString(clientId)}");
    if (result.StatusCode == HttpStatusCode.NotFound)
    {
      return (await result.Content.ReadAsStringAsync()).Contains(CLIENT_NOT_FOUND, StringComparison.Ordinal)
        ? new ClientAccessState(false, false, [])
        : await GetAccessOfOlderIdentity(clientId);
    }

    return result.IsSuccessStatusCode ? Cache(clientId, await result.Content.ReadFromJsonAsync<ClientAccessState>(jsonOptions)) : null;
  }

  // Older identity services know no approval, so every client is approved.
  private async Task<ClientAccessState?> GetAccessOfOlderIdentity(string clientId)
  {
    using var result = await Get($"clientinfo/{Uri.EscapeDataString(clientId)}/groups");
    if (result.StatusCode == HttpStatusCode.NotFound)
    {
      return new ClientAccessState(true, true, []);
    }

    return result.IsSuccessStatusCode ? Cache(clientId, new ClientAccessState(true, true, await result.Content.ReadFromJsonAsync<List<Guid>>() ?? [])) : null;
  }

  // A waiting client is not cached, so it gets its data at once after the approval.
  private ClientAccessState? Cache(string clientId, ClientAccessState? access)
  {
    if (access is { IsApproved: true })
    {
      cache.Set($"{CACHE_KEY}{clientId}", access, new MemoryCacheEntryOptions().SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));
    }

    return access;
  }

  public async Task<bool?> Exists(string clientId)
  {
    var result = await Get($"clientinfo/{Uri.EscapeDataString(clientId)}/groups");
    return result.StatusCode == HttpStatusCode.NotFound ? false : result.IsSuccessStatusCode ? true : null;
  }

  public async Task<AdminPermissions?> GetAdminPermissions(long userId, string? sessionId = null)
  {
    var cacheKey = $"{PERMISSIONS_CACHE_KEY}{userId}_{sessionId}";
    if (cache.TryGetValue(cacheKey, out AdminPermissions? cachedPermissions) && cachedPermissions != null)
    {
      return cachedPermissions;
    }

    var reset = permissionsReset.Token;
    HttpResponseMessage result;
    try
    {
      result = await Get($"admininfo/{userId}/permissions{(string.IsNullOrEmpty(sessionId) ? string.Empty : $"?sessionId={Uri.EscapeDataString(sessionId)}")}");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
      logger.LogWarning("Loading the permissions of admin {UserId} failed: {Error}", userId, ex.Message);
      return null;
    }

    if (!result.IsSuccessStatusCode)
    {
      logger.LogWarning("Loading the permissions of admin {UserId} failed with {StatusCode}.", userId, result.StatusCode);
      return null;
    }

    var permissions = await result.Content.ReadFromJsonAsync<AdminPermissions>(jsonOptions);
    if (permissions != null)
    {
      cache.Set(cacheKey, permissions, new MemoryCacheEntryOptions()
        .SetAbsoluteExpiration(permissionsCacheDuration)
        .AddExpirationToken(new CancellationChangeToken(reset)));
    }

    return permissions;
  }

  public async Task<bool?> AdminExists(long userId)
  {
    using var result = await Get($"admininfo/{userId}/permissions");
    if (result.StatusCode == HttpStatusCode.NotFound)
    {
      // without the code the endpoint is missing, e.g. in an older identity service
      return (await result.Content.ReadAsStringAsync()).Contains(ADMIN_NOT_FOUND, StringComparison.Ordinal) ? false : null;
    }

    return result.IsSuccessStatusCode ? true : null;
  }

  private async Task<HttpResponseMessage> Get(string path)
  {
    var result = await Send(path);
    if (result.StatusCode != HttpStatusCode.Unauthorized)
    {
      return result;
    }

    // the identity service does not accept the cached token anymore, e.g. because its keys changed
    result.Dispose();
    cache.Remove(TOKEN_CACHE_KEY);
    return await Send(path);
  }

  private async Task<HttpResponseMessage> Send(string path)
  {
    using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1.0/identity/internal/{path}");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync());
    return await httpClient.SendAsync(request);
  }

  private async Task<string> GetAccessTokenAsync()
  {
    if (cache.TryGetValue(TOKEN_CACHE_KEY, out string? cachedToken) && cachedToken != null)
    {
      return cachedToken;
    }

    var clientId = configuration["ApiClient:ClientId"] ?? throw new ArgumentNullException("ApiClient:ClientId", "An api client id must be provided.");
    var clientSecret = configuration["ApiClient:ClientSecret"] ?? throw new ArgumentNullException("ApiClient:ClientId", "An api client id must be provided.");

    var requestData = new Dictionary<string, string>
    {
        { "grant_type", "client_credentials" },
        { "client_id", clientId},
        { "client_secret",  clientSecret},
        { "scope", "wekode.mml.identity.internal" }
    };

    var response = await httpClient.PostAsync("api/v1.0/identity/connect/token", new FormUrlEncodedContent(requestData));

    if (!response.IsSuccessStatusCode)
    {
      return string.Empty;
    }

    var content = await response.Content.ReadAsStringAsync();
    using var json = JsonDocument.Parse(content);
    var accessToken = json.RootElement.GetProperty("access_token").GetString();
    var lifetime = TimeSpan.FromSeconds(json.RootElement.GetProperty("expires_in").GetInt32()) - tokenExpiryMargin;
    if (accessToken != null && lifetime > TimeSpan.Zero)
    {
      cache.Set(TOKEN_CACHE_KEY, accessToken, lifetime);
    }

    return accessToken ?? string.Empty;
  }

  public async Task Handle(ClientStateUpdated message)
  {
    cache.Remove($"{CACHE_KEY}{message.ClientId}");
  }

  public Task Handle(AdminPermissionsChanged message)
  {
    // Cancelling the token also discards permissions that are being loaded while the change arrives.
    Interlocked.Exchange(ref permissionsReset, new CancellationTokenSource()).Cancel();
    return Task.CompletedTask;
  }
}
