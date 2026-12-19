using Media.API.Authorization;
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

namespace Media.API.Services;

public class AuthorizationClient(HttpClient httpClient, IMemoryCache cache, IConfiguration configuration, ILogger<AuthorizationClient> logger) : IAuthorizationClient, IHandleMessages<ClientStateUpdated>, IHandleMessages<AdminPermissionsChanged>
{
  private const string PERMISSIONS_CACHE_KEY = "MML_ADMIN_PERMISSIONS_";
  private static readonly TimeSpan permissionsCacheDuration = TimeSpan.FromMinutes(1);
  private static readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web);
  private static CancellationTokenSource permissionsReset = new();
  private string? accessToken;
  private DateTime expiresAt = DateTime.UtcNow;
  private const string CACHE_KEY = "MML_CLIENT_GROUPS_";

  public async Task<List<Guid>?> GetGroups(string clientId, bool cached = true)
  {
    if (cached && cache.TryGetValue($"{CACHE_KEY}{clientId}", out List<Guid>? cachedGroups))
    {
      return cachedGroups ?? [];
    }

    var token = await GetAccessTokenAsync();
    httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    var result = await httpClient.GetAsync($"api/v1.0/identity/internal/clientinfo/{clientId}/groups");
    if (result.StatusCode == HttpStatusCode.NotFound)
    {
      return [];
    }

    if (!result.IsSuccessStatusCode)
    {
      return null;
    }

    var groups = await result.Content.ReadFromJsonAsync<List<Guid>>();
    if (groups != null)
    {
      var cacheEntryOptions = new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromMinutes(5));
      cache.Set($"{CACHE_KEY}{clientId}", groups, cacheEntryOptions);
    }

    return groups ?? [];
  }

  public async Task<bool?> Exists(string clientId)
  {
    var token = await GetAccessTokenAsync();
    httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    var result = await httpClient.GetAsync($"api/v1.0/identity/internal/clientinfo/{Uri.EscapeDataString(clientId)}/groups");
    return result.StatusCode == HttpStatusCode.NotFound ? false : result.IsSuccessStatusCode ? true : null;
  }

  public async Task<AdminPermissions?> GetAdminPermissions(long userId)
  {
    if (cache.TryGetValue($"{PERMISSIONS_CACHE_KEY}{userId}", out AdminPermissions? cachedPermissions) && cachedPermissions != null)
    {
      return cachedPermissions;
    }

    var reset = permissionsReset.Token;
    HttpResponseMessage result;
    try
    {
      httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync());
      result = await httpClient.GetAsync($"api/v1.0/identity/internal/admininfo/{userId}/permissions");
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
      cache.Set($"{PERMISSIONS_CACHE_KEY}{userId}", permissions, new MemoryCacheEntryOptions()
        .SetAbsoluteExpiration(permissionsCacheDuration)
        .AddExpirationToken(new CancellationChangeToken(reset)));
    }

    return permissions;
  }

  private async Task<string> GetAccessTokenAsync()
  {
    if (accessToken != null && expiresAt > DateTime.UtcNow.AddSeconds(30))
    {
      return accessToken;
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
    accessToken = json.RootElement.GetProperty("access_token").GetString();
    int expiresInSeconds = json.RootElement.GetProperty("expires_in").GetInt32();
    expiresAt = DateTime.UtcNow.AddSeconds(expiresInSeconds);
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
