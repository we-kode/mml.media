using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Models;
using Media.Application.Models.Options;
using Media.Application.Types;
using Media.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreams;

public class LivestreamSourceTesterTests
{
  private sealed class StubHandler(HttpStatusCode status, string mediaType, string body) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var content = new StringContent(body);
      content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
      return Task.FromResult(new HttpResponseMessage(status) { Content = content });
    }
  }

  private static Task<string?> Test(LivestreamSourceType type, string url, HttpStatusCode status, string mediaType, string body)
  {
    var services = new ServiceCollection();
    services.AddSingleton(new LivestreamSourceClient(new HttpClient(new StubHandler(status, mediaType, body))));
    var tester = new LivestreamSourceTester(services.BuildServiceProvider(), Mock.Of<IAudioDevices>(), new LivestreamSourceValidator(new LivestreamOptions()));
    return tester.Test(type, new LivestreamSource { Url = url }, new LivestreamSecret(), TestContext.Current.CancellationToken);
  }

  [Theory]
  [InlineData("http://radio.example/live", HttpStatusCode.OK, "audio/mpeg", "ID3audio data", null)]
  [InlineData("http://radio.example/live.m3u8", HttpStatusCode.OK, "application/vnd.apple.mpegurl", "#EXTM3U\n#EXTINF:1,\na.ts", null)]
  [InlineData("http://radio.example/live", HttpStatusCode.OK, "text/html", "<html>login</html>", LivestreamErrors.InvalidResponse)]
  [InlineData("http://radio.example/live.m3u8", HttpStatusCode.OK, "application/vnd.apple.mpegurl", "<html>", LivestreamErrors.InvalidResponse)]
  [InlineData("http://radio.example/live", HttpStatusCode.Unauthorized, "text/plain", "", LivestreamErrors.SourceUnauthorized)]
  [InlineData("http://radio.example/live", HttpStatusCode.NotFound, "text/plain", "", LivestreamErrors.SourceUnreachable)]
  public async Task Test_InternetRadio_ChecksReachabilityCredentialsAndFormat(string url, HttpStatusCode status, string mediaType, string body, string? code)
  {
    Assert.Equal(code, await Test(LivestreamSourceType.HttpPull, url, status, mediaType, body));
  }

  [Theory]
  [InlineData(HttpStatusCode.MethodNotAllowed, null)]
  [InlineData(HttpStatusCode.NotFound, LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.Forbidden, LivestreamErrors.SourceUnauthorized)]
  public async Task Test_WhepSource_AcceptsAnEndpointWhichOnlyTakesOffers(HttpStatusCode status, string? code)
  {
    Assert.Equal(code, await Test(LivestreamSourceType.WebRtcPull, "https://whep.example/live/whep", status, "text/plain", ""));
  }
}
