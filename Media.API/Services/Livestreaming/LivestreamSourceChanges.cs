using Media.API.Contracts.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Reads the source and the credentials of livestreams, which admins change or test. Empty credentials keep the stored ones, as long as the
/// source type and the host stay the same, so admins never have to see stored credentials again.
/// </summary>
public class LivestreamSourceChanges(ILivestreamRepository repository, ILivestreamSecretProtector protector)
{
  /// <summary>
  /// Reads the source of a change request. Requests of admin apps without source types send only an url, which becomes an internet radio
  /// source, or nothing, which keeps the stored source.
  /// </summary>
  /// <param name="request">The requested change.</param>
  /// <param name="existing">The stored livestream or null for a new one.</param>
  /// <returns>The requested source or null, if its url is invalid.</returns>
  public LivestreamSourceChange? Read(LivestreamChangeRequest request, LivestreamSettings? existing)
  {
    if (request.SourceType == null)
    {
      if (string.IsNullOrWhiteSpace(request.Url))
      {
        return existing == null ? null : new(existing.SourceType, existing.Source, new LivestreamSecret(), existing.Migrated);
      }

      var split = LivestreamSourceExtensions.SplitCredentials(request.Url);
      if (split == null)
      {
        return null;
      }

      split.Value.Source.OnDemand = true;
      return new(LivestreamSourceType.HttpPull, split.Value.Source, split.Value.Secret, true);
    }

    var type = request.SourceType.Value;
    var requested = request.Source ?? new LivestreamSource();
    var secret = request.Secret ?? new LivestreamSecret();
    var source = new LivestreamSource();
    if (type.IsLocal())
    {
      source.Device = requested.Device?.Trim();
      source.Inputs = requested.Inputs;
    }
    else if (type.IsPull())
    {
      var split = LivestreamSourceExtensions.SplitCredentials(requested.Url);
      if (split == null)
      {
        return null;
      }

      source = split.Value.Source;
      source.OnDemand = requested.OnDemand;
      source.Channel = type == LivestreamSourceType.ChannelServer ? requested.Channel?.Trim() : null;
      source.HeaderName = string.IsNullOrWhiteSpace(requested.HeaderName) ? null : requested.HeaderName.Trim();
      source.QueryName = string.IsNullOrWhiteSpace(requested.QueryName) ? null : requested.QueryName.Trim();
      secret.Username = Coalesce(secret.Username, split.Value.Secret.Username);
      secret.Password = Coalesce(secret.Password, split.Value.Secret.Password);
      secret.Token = Coalesce(secret.Token, split.Value.Secret.Token);
      secret.Query = Coalesce(secret.Query, split.Value.Secret.Query);
    }

    return new(type, source, secret, false);
  }

  /// <summary>
  /// Returns the credentials to store for a change in encrypted form: the entered ones completed by the stored ones.
  /// </summary>
  /// <param name="request">The requested change.</param>
  /// <param name="existing">The stored livestream or null for a new one.</param>
  /// <param name="change">The source read from the request.</param>
  /// <returns>The encrypted credentials or null, if the source needs none.</returns>
  public string? ProtectedSecret(LivestreamChangeRequest request, LivestreamSettings? existing, LivestreamSourceChange change)
  {
    if (!change.Type.IsPull())
    {
      return null;
    }

    var stored = StoredSecret(request, existing, change);
    return change.Secret.IsEmpty ? stored : protector.Protect(Merge(change.Secret, stored == null ? null : protector.Unprotect(stored)));
  }

  /// <summary>
  /// Returns the credentials, with which a change is tested: the entered ones completed by the stored ones.
  /// </summary>
  /// <param name="request">The requested change.</param>
  /// <param name="existing">The stored livestream or null for a new one.</param>
  /// <param name="change">The source read from the request.</param>
  /// <returns>The credentials.</returns>
  public LivestreamSecret Secret(LivestreamChangeRequest request, LivestreamSettings? existing, LivestreamSourceChange change)
  {
    var stored = StoredSecret(request, existing, change);
    return Merge(change.Secret, stored == null ? null : protector.Unprotect(stored));
  }

  /// <summary>
  /// Returns the stored api key of the channel server of a livestream, if the requested url belongs to the same server.
  /// </summary>
  /// <param name="id">Id of the livestream or null for a new one.</param>
  /// <param name="url">The url of the channel server.</param>
  /// <returns>The api key or null.</returns>
  public string? StoredApiKey(Guid? id, string url)
  {
    if (!id.HasValue || !repository.Exists(id.Value))
    {
      return null;
    }

    var settings = repository.Load(id.Value);
    var stored = repository.LoadProtectedSecret(settings.RecordId);
    return settings.SourceType == LivestreamSourceType.ChannelServer && stored != null && SameHost(settings.Source.Url, url)
      ? protector.Unprotect(stored)?.Token
      : null;
  }

  private string? StoredSecret(LivestreamChangeRequest request, LivestreamSettings? existing, LivestreamSourceChange change) =>
    !request.RemoveSecret && existing != null && existing.SourceType == change.Type && SameHost(existing.Source.Url, change.Source.Url)
      ? repository.LoadProtectedSecret(existing.RecordId)
      : null;

  private static LivestreamSecret Merge(LivestreamSecret secret, LivestreamSecret? current) => new()
  {
    Username = Coalesce(secret.Username, current?.Username),
    Password = Coalesce(secret.Password, current?.Password),
    Token = Coalesce(secret.Token, current?.Token),
    Query = Coalesce(secret.Query, current?.Query),
  };

  private static string? Coalesce(string? value, string? fallback) => string.IsNullOrEmpty(value) ? fallback : value;

  /// <summary>
  /// Determines if two urls lead to the same server, so credentials of the first one may be sent to the second one.
  /// </summary>
  /// <param name="first">The url the credentials were entered for.</param>
  /// <param name="second">The url they are to be sent to.</param>
  /// <returns>True, if scheme, host and port are equal.</returns>
  public static bool SameHost(string? first, string? second) =>
    Uri.TryCreate(first, UriKind.Absolute, out var a) && Uri.TryCreate(second, UriKind.Absolute, out var b)
    && Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}
