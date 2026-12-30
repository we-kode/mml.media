using Media.API.Services.Livestreaming;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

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

  private sealed class FailingHandler(Exception error) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromException<HttpResponseMessage>(error);
  }

  private static Task<LivestreamTestResult> Test(LivestreamSourceType type, string url, HttpStatusCode status, string mediaType, string body) =>
    Test(type, url, new StubHandler(status, mediaType, body));

  private static Task<LivestreamTestResult> Test(LivestreamSourceType type, string url, HttpMessageHandler handler)
  {
    var services = new ServiceCollection();
    services.AddSingleton(new LivestreamSourceClient(new HttpClient(handler)));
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
    Assert.Equal(code, (await Test(LivestreamSourceType.HttpPull, url, status, mediaType, body)).Code);
  }

  [Theory]
  [InlineData(HttpStatusCode.MethodNotAllowed, null)]
  [InlineData(HttpStatusCode.NotFound, LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.Forbidden, LivestreamErrors.SourceUnauthorized)]
  public async Task Test_WhepSource_AcceptsAnEndpointWhichOnlyTakesOffers(HttpStatusCode status, string? code)
  {
    Assert.Equal(code, (await Test(LivestreamSourceType.WebRtcPull, "https://whep.example/live/whep", status, "text/plain", "")).Code);
  }

  [Theory]
  [InlineData("http://radio.example/live", HttpStatusCode.NotFound, "text/plain", "", LivestreamTestReasons.HttpError, 404, null)]
  [InlineData("http://radio.example/live", HttpStatusCode.ServiceUnavailable, "text/plain", "", LivestreamTestReasons.HttpError, 503, null)]
  [InlineData("http://radio.example/live", HttpStatusCode.OK, "text/html", "<html>login</html>", LivestreamTestReasons.UnsupportedFormat, null, "text/html")]
  [InlineData("http://radio.example/live.m3u8", HttpStatusCode.OK, "text/html", "<html>", LivestreamTestReasons.NotAPlaylist, null, "text/html")]
  [InlineData("http://radio.example/live", HttpStatusCode.OK, "audio/mpeg", "", LivestreamTestReasons.EmptyResponse, null, "audio/mpeg")]
  public async Task Test_FailingSource_TellsTheReasonWithStatusAndContentType(string url, HttpStatusCode status, string mediaType, string body, string reason, int? code, string? contentType)
  {
    var result = await Test(LivestreamSourceType.HttpPull, url, status, mediaType, body);

    Assert.Equal(reason, result.Reason);
    Assert.Equal(code, result.Status);
    if (reason != LivestreamTestReasons.EmptyResponse)
    {
      Assert.Equal(contentType, result.ContentType);
    }
  }

  public static TheoryData<Exception, string> ConnectionErrors => new()
  {
    { new HttpRequestException(HttpRequestError.NameResolutionError), LivestreamTestReasons.HostNotFound },
    { new HttpRequestException("failed", new SocketException((int)SocketError.HostNotFound)), LivestreamTestReasons.HostNotFound },
    { new HttpRequestException("failed", new SocketException((int)SocketError.ConnectionRefused)), LivestreamTestReasons.ConnectionRefused },
    { new HttpRequestException("failed", new SocketException((int)SocketError.NetworkUnreachable)), LivestreamTestReasons.HostUnreachable },
    { new HttpRequestException("failed", new AuthenticationException("certificate")), LivestreamTestReasons.TlsFailed },
    { new HttpRequestException("failed", new SourceRequestException(LivestreamTestReasons.ForbiddenTarget, "internal")), LivestreamTestReasons.ForbiddenTarget },
    { new TaskCanceledException("timeout"), LivestreamTestReasons.Timeout },
  };

  [Theory]
  [MemberData(nameof(ConnectionErrors))]
  public async Task Test_UnreachableSource_TellsTheReasonOfTheConnection(Exception error, string reason)
  {
    var result = await Test(LivestreamSourceType.HttpPull, "https://radio.example/live", new FailingHandler(error));

    Assert.Equal(LivestreamErrors.SourceUnreachable, result.Code);
    Assert.Equal(reason, result.Reason);
  }

  [Theory]
  [InlineData("b", null, null)]
  [InlineData("c", null, LivestreamTestReasons.ChannelNotLive)]
  [InlineData("y", null, null)]
  [InlineData("missing", LivestreamErrors.UnknownChannel, null)]
  public async Task Test_ChannelServer_SearchesTheChosenChannelOnAllPages(string channel, string? code, string? reason)
  {
    var client = new Mock<IChannelServerClient>();
    client.Setup(c => c.List("http://channels.example", "key", null, 0, List.Take, It.IsAny<CancellationToken>()))
      .ReturnsAsync((new LivestreamChannels { TotalCount = 102, Items = [new("a", "A", null, true), new("b", "B", null, true), new("c", "C", null, false), .. Enumerable.Range(0, 97).Select(i => new LivestreamChannel($"x{i}", "X", null, true))] }, null));
    client.Setup(c => c.List("http://channels.example", "key", null, List.Take, List.Take, It.IsAny<CancellationToken>()))
      .ReturnsAsync((new LivestreamChannels { TotalCount = 102, Items = [new("y", "Y", null, true), new("z", "Z", null, true)] }, null));
    var services = new ServiceCollection();
    services.AddSingleton(client.Object);
    var tester = new LivestreamSourceTester(services.BuildServiceProvider(), Mock.Of<IAudioDevices>(), new LivestreamSourceValidator(new LivestreamOptions()));

    var result = await tester.Test(LivestreamSourceType.ChannelServer, new LivestreamSource { Url = "http://channels.example", Channel = channel }, new LivestreamSecret { Token = "key" }, TestContext.Current.CancellationToken);

    Assert.Equal((code, reason), (result.Code, result.Reason));
  }

  [Fact]
  public async Task Test_ChannelServer_ReturnsTheErrorOfTheChannelServer()
  {
    var client = new Mock<IChannelServerClient>();
    client.Setup(c => c.List(It.IsAny<string>(), It.IsAny<string?>(), null, 0, List.Take, It.IsAny<CancellationToken>())).ReturnsAsync(((LivestreamChannels?)null, LivestreamErrors.SourceUnauthorized));
    var services = new ServiceCollection();
    services.AddSingleton(client.Object);
    var tester = new LivestreamSourceTester(services.BuildServiceProvider(), Mock.Of<IAudioDevices>(), new LivestreamSourceValidator(new LivestreamOptions()));

    var result = await tester.Test(LivestreamSourceType.ChannelServer, new LivestreamSource { Url = "http://channels.example", Channel = "a" }, new LivestreamSecret(), TestContext.Current.CancellationToken);

    Assert.Equal(LivestreamErrors.SourceUnauthorized, result.Code);
  }
}
