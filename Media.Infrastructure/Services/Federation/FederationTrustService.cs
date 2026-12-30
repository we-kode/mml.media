using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.Application.Types.Federation;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Federation;

public class FederationTrustService(
  IFederationPeerRepository peerRepository,
  IFederationJobRepository jobRepository,
  IFederationClient client,
  IFederationAuditLogger audit,
  IFederationNotifier notifier,
  FederationOptions options,
  IFederationAssertionService assertions,
  IFederationKeyStore keyStore,
  ISettingRepository settingRepository,
  IMemoryCache cache) : IFederationTrustService
{
  private const string PublishedUrlKey = "FederationPublishedUrl";
  private const int MaxNonceLength = 128;
  private const string RefreshCacheKey = "MML_FEDERATION_KEY_REFRESH_";
  private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

  public async Task<(Peer Peer, IDictionary<string, object> Claims)?> Authenticate(string assertion, params PeerState[] states)
  {
    var issuer = assertions.ReadClaim(assertion, "iss");
    if (string.IsNullOrWhiteSpace(issuer))
    {
      return null;
    }

    var peer = peerRepository.GetByInstance(issuer);
    if (peer == null || peer.Instance != issuer || !states.Contains(peer.State))
    {
      return null;
    }

    var result = await assertions.Validate(assertion, peer.Instance, peer.Jwks).ConfigureAwait(false);
    if (result.UnknownKey && MayRefresh(peer))
    {
      try
      {
        peer = await RefreshKeys(peer).ConfigureAwait(false);
        result = await assertions.Validate(assertion, peer.Instance, peer.Jwks).ConfigureAwait(false);
      }
      catch (FederationException)
      {
        return null;
      }
    }

    return result.IsValid ? (peer, result.Claims) : null;
  }

  public async Task<Peer> RefreshKeys(Peer peer)
  {
    var jwks = await client.GetJwks(peer.JwksUri).ConfigureAwait(false);
    var changed = jwks != peer.Jwks;
    peer.Jwks = jwks;
    peer.JwksUpdatedAt = DateTime.UtcNow;
    await peerRepository.Update(peer).ConfigureAwait(false);

    if (changed)
    {
      await audit.Log(AuditAction.KeysChanged, AuditStatus.Success, peer.Instance, Env.INSTANCE, message: "Public keys of the partner were updated.").ConfigureAwait(false);
    }

    return peer;
  }

  public async Task RotateKeys()
  {
    if (!options.IsEnabled || !keyStore.Rotate(DateTime.UtcNow))
    {
      return;
    }

    foreach (var peer in peerRepository.ListByState(PeerState.Linked, PeerState.ResponsePending))
    {
      await jobRepository.Enqueue(peer.PeerId, FederationJobType.KeysChanged).ConfigureAwait(false);
    }
  }

  public async Task AnnounceAddress()
  {
    if (!options.IsEnabled)
    {
      return;
    }

    var current = options.PublicUrl!.TrimEnd('/');
    var published = settingRepository.Get(PublishedUrlKey, string.Empty);
    if (string.Equals(published, current, StringComparison.OrdinalIgnoreCase))
    {
      return;
    }

    // partners waiting for the approval of this instance are informed after they received the approval.
    if (!string.IsNullOrEmpty(published))
    {
      foreach (var peer in peerRepository.ListByState(PeerState.Requested, PeerState.ResponsePending, PeerState.Linked))
      {
        await jobRepository.Enqueue(peer.PeerId, FederationJobType.AddressChanged).ConfigureAwait(false);
      }
    }

    settingRepository.Save(PublishedUrlKey, current);
  }

  public async Task<FederationJobResult> SendAddress(Peer peer)
  {
    // the partner accepts requests of this instance only after it received the approval.
    if (peer.State == PeerState.ResponsePending)
    {
      return FederationJobResult.Retry("The partner is informed after it received the approval.");
    }

    using var response = await client.Send(peer.Endpoint, peer.Instance, HttpMethod.Post, "address-changed",
      JsonContent.Create(new { baseUrl = options.PublicUrl!.TrimEnd('/') })).ConfigureAwait(false);
    var result = FederationJobResult.FromResponse(response);
    if (result == FederationJobResult.Success)
    {
      await audit.Log(AuditAction.AddressChanged, AuditStatus.Success, Env.INSTANCE, peer.Instance, message: "Partner was informed about the new address.").ConfigureAwait(false);
    }

    return result;
  }

  public async Task<Peer> ChangeAddress(Peer peer, string baseUrl)
  {
    var normalizedUrl = FederationHttpHandler.ValidateUrl(baseUrl).GetLeftPart(UriPartial.Authority);
    if (string.Equals(peer.BaseUrl, normalizedUrl, StringComparison.OrdinalIgnoreCase))
    {
      return peer;
    }

    var discovery = await client.GetDiscovery(normalizedUrl).ConfigureAwait(false);
    if (discovery.Instance != peer.Instance)
    {
      throw new FederationException(FederationErrors.InvalidDiscovery);
    }

    // public keys can be copied, so the partner at the new address must sign a random value with a known key.
    var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    using (var response = await client.Send(discovery.Endpoint, peer.Instance, HttpMethod.Post, "proof", JsonContent.Create(new { nonce })).ConfigureAwait(false))
    {
      var proof = response.IsSuccessStatusCode ? await ReadProof(response).ConfigureAwait(false) : null;
      var result = proof == null ? null : await assertions.Validate(proof, peer.Instance, peer.Jwks).ConfigureAwait(false);
      if (result is not { IsValid: true } || result.Claims.Text(FederationClaims.Nonce) != nonce)
      {
        throw new FederationException(FederationErrors.UnknownKeys);
      }
    }

    var jwks = await client.GetJwks(discovery.JwksUri).ConfigureAwait(false);

    var previousUrl = peer.BaseUrl;
    peer.BaseUrl = normalizedUrl;
    peer.Endpoint = discovery.Endpoint;
    peer.JwksUri = discovery.JwksUri;
    peer.Jwks = jwks;
    peer.JwksUpdatedAt = DateTime.UtcNow;
    await peerRepository.Update(peer).ConfigureAwait(false);
    await jobRepository.Reschedule(peer.PeerId, DateTime.UtcNow).ConfigureAwait(false);

    await audit.Log(AuditAction.AddressChanged, AuditStatus.Success, peer.Instance, Env.INSTANCE,
      message: $"Address of the partner changed from {previousUrl} to {normalizedUrl}.").ConfigureAwait(false);
    await notifier.PeerChanged(peer).ConfigureAwait(false);
    return peer;
  }

  public string CreateProof(Peer peer, string nonce)
  {
    if (string.IsNullOrWhiteSpace(nonce) || nonce.Length > MaxNonceLength)
    {
      throw new FederationException(FederationErrors.InvalidAssertion);
    }

    return assertions.Create(peer.Instance, new Dictionary<string, object> { [FederationClaims.Nonce] = nonce });
  }

  private static async Task<string?> ReadProof(HttpResponseMessage response)
  {
    try
    {
      return (await response.Content.ReadFromJsonAsync<Dictionary<string, string>>().ConfigureAwait(false))?.GetValueOrDefault("assertion");
    }
    catch (JsonException)
    {
      return null;
    }
  }

  private bool MayRefresh(Peer peer)
  {
    var cacheKey = $"{RefreshCacheKey}{peer.PeerId}";
    if (cache.TryGetValue(cacheKey, out _))
    {
      return false;
    }

    cache.Set(cacheKey, true, RefreshInterval);
    return true;
  }
}
