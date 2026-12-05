using Media.Application.Models;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services;

/// <summary>
/// Requests pulled http sources of livestreams with their credentials. The client never follows redirects and only connects to addresses allowed for livestream sources.
/// </summary>
public class LivestreamSourceClient(HttpClient client)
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
    AutomaticDecompression = DecompressionMethods.None,
    ConnectTimeout = TimeSpan.FromSeconds(10),
    ConnectCallback = (context, cancellationToken) => AllowedAddressConnector.Connect(context, validator.IsAllowedAddress, cancellationToken),
  };

  /// <summary>
  /// Requests an url of a source. The credentials are only sent, if the url belongs to the scheme, host and port of the source.
  /// </summary>
  /// <param name="url">The requested url.</param>
  /// <param name="source">The settings of the source.</param>
  /// <param name="secret">The credentials of the source.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The response, whose content is not read yet.</returns>
  /// <exception cref="UnauthorizedAccessException">If the source rejects the credentials.</exception>
  /// <exception cref="HttpRequestException">If the source can not be reached or answers with an error.</exception>
  public async Task<HttpResponseMessage> Get(Uri url, LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    var sameSource = Uri.TryCreate(source.Url, UriKind.Absolute, out var sourceUrl)
      && Uri.Compare(url, sourceUrl, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    var target = sameSource ? WithCredentialQuery(url, source, secret) : url;
    using var request = new HttpRequestMessage(HttpMethod.Get, target);
    request.Headers.UserAgent.ParseAdd("MyMediaLib-Livestream/1.0");
    if (sameSource)
    {
      if (!string.IsNullOrEmpty(secret.Username) || !string.IsNullOrEmpty(secret.Password))
      {
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{secret.Username}:{secret.Password}")));
      }
      else if (!string.IsNullOrEmpty(secret.Token) && source.QueryName == null)
      {
        if (source.HeaderName == null)
        {
          request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret.Token);
        }
        else
        {
          request.Headers.TryAddWithoutValidation(source.HeaderName, secret.Token);
        }
      }
    }

    var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
    {
      response.Dispose();
      throw new UnauthorizedAccessException($"The source rejected the credentials with {(int)response.StatusCode}.");
    }

    if (!response.IsSuccessStatusCode)
    {
      var status = response.StatusCode;
      response.Dispose();
      throw new HttpRequestException($"The source answered with {(int)status}.", null, status);
    }

    return response;
  }

  private static Uri WithCredentialQuery(Uri url, LivestreamSource source, LivestreamSecret secret)
  {
    var parameters = new[]
    {
      url.Query.TrimStart('?'),
      secret.Query,
      source.QueryName != null && secret.Token != null ? $"{Uri.EscapeDataString(source.QueryName)}={Uri.EscapeDataString(secret.Token)}" : null,
    };
    return new UriBuilder(url) { Query = string.Join('&', Array.FindAll(parameters, p => !string.IsNullOrEmpty(p))) }.Uri;
  }
}
