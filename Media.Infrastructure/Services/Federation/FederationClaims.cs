using System.Collections.Generic;

namespace Media.Infrastructure.Services.Federation;

/// <summary>
/// Claims of the assertions, which partner instances exchange.
/// </summary>
internal static class FederationClaims
{
  internal const string RequestId = "request_id";
  internal const string BaseUrl = "base_url";
  internal const string Accepted = "accepted";
  internal const string Invitation = "invitation";
  internal const string Nonce = "nonce";

  /// <summary>
  /// Returns the text of a claim or null, if it is missing.
  /// </summary>
  /// <param name="claims">The claims.</param>
  /// <param name="name">Name of the claim.</param>
  internal static string? Text(this IDictionary<string, object> claims, string name) => claims.TryGetValue(name, out var value) ? value?.ToString() : null;
}
