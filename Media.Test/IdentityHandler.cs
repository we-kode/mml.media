using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Test;

/// <summary>
/// Issues access tokens like the identity service and answers all other requests with the given answer.
/// </summary>
public class IdentityHandler(Func<string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
{
  public IdentityHandler(Func<(HttpStatusCode Status, string Body)> answer) : this(_ => answer())
  {
  }

  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    var (status, body) = request.Method == HttpMethod.Post ? (HttpStatusCode.OK, "{\"access_token\":\"token\",\"expires_in\":3600}") : answer(request.RequestUri!.AbsolutePath);
    return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
  }
}
