using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.Exceptions;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Livestreaming;

/// <summary>
/// Requests pulled http sources of livestreams with their credentials. Redirects are followed up to <see cref="MaxRedirects"/> times, only to http and https
/// and to hosts allowed for livestream sources. Credentials are only sent to the scheme, host and port of the source, never to the target of a redirect
/// on another server. The client only connects to addresses allowed for livestream sources.
/// </summary>
/// <param name="client">The http client with the handler of <see cref="CreateHandler"/>.</param>
/// <param name="validator">Checks the hosts of redirects or null to check only their addresses.</param>
public class LivestreamSourceClient(HttpClient client, ILivestreamSourceValidator? validator = null)
{
  /// <summary>
  /// Most redirects, which are followed for one request.
  /// </summary>
  public const int MaxRedirects = 5;

  /// <summary>
  /// Option of the request, which answered, with its url without credentials, e.g. after redirects.
  /// </summary>
  public static readonly HttpRequestOptionsKey<Uri> RequestedUrl = new("Livestream.RequestedUrl");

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
  /// Requests an url of a source and follows its redirects. The credentials are only sent, if the requested url belongs to the scheme, host and port
  /// of the source. The url, which answered, is in the option <see cref="RequestedUrl"/> of <see cref="HttpResponseMessage.RequestMessage"/>.
  /// </summary>
  /// <param name="url">The requested url.</param>
  /// <param name="source">The settings of the source.</param>
  /// <param name="secret">The credentials of the source.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The response, whose content is not read yet.</returns>
  /// <exception cref="UnauthorizedAccessException">If the source rejects the credentials.</exception>
  /// <exception cref="HttpRequestException">If the source can not be reached, answers with an error or redirects too often or to a forbidden target.</exception>
  public async Task<HttpResponseMessage> Get(Uri url, LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    var current = url;
    for (var redirects = 0; ; redirects++)
    {
      var response = await Send(current, source, secret, cancellationToken).ConfigureAwait(false);
      if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
      {
        response.Dispose();
        throw new UnauthorizedAccessException($"The source rejected the credentials with {(int)response.StatusCode}.");
      }

      if (IsRedirect(response.StatusCode) && response.Headers.Location is { } location)
      {
        response.Dispose();
        var next = location.IsAbsoluteUri ? location : new Uri(current, location);
        if (redirects >= MaxRedirects)
        {
          throw new SourceRequestException(LivestreamTestReasons.TooManyRedirects, $"The source redirected more than {MaxRedirects} times.");
        }

        if (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps
          || (validator != null && !await validator.IsAllowedHost(next.IdnHost, cancellationToken).ConfigureAwait(false)))
        {
          throw new SourceRequestException(LivestreamTestReasons.ForbiddenTarget, "The source redirected to a forbidden target.");
        }

        current = next;
        continue;
      }

      if (!response.IsSuccessStatusCode)
      {
        var status = response.StatusCode;
        response.Dispose();
        throw new HttpRequestException($"The source answered with {(int)status}.", null, status);
      }

      return response;
    }
  }

  private async Task<HttpResponseMessage> Send(Uri url, LivestreamSource source, LivestreamSecret secret, CancellationToken cancellationToken)
  {
    var sameSource = Uri.TryCreate(source.Url, UriKind.Absolute, out var sourceUrl)
      && Uri.Compare(url, sourceUrl, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    var request = new HttpRequestMessage(HttpMethod.Get, sameSource ? WithCredentialQuery(url, source, secret) : url);
    request.Options.Set(RequestedUrl, url);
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
    response.RequestMessage ??= request;
    return response;
  }

  private static bool IsRedirect(HttpStatusCode status) =>
    status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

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
