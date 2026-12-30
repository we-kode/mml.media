using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

public class MediaMtxClientTests
{
  private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
  {
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
      return Task.FromResult(respond(request));
    }
  }

  private static HttpResponseMessage Response(HttpStatusCode status, string body = "{}") =>
    new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

  private static (MediaMtxClient Client, StubHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
  {
    var handler = new StubHandler(respond);
    return (new MediaMtxClient(new HttpClient(handler) { BaseAddress = new Uri("http://mediamtx:9997/") }), handler);
  }

  [Fact]
  public async Task ListPaths_LoadsAllPagesAndTheReadersWithTheirTypes()
  {
    var (client, handler) = Create(request => request.RequestUri!.Query.Contains("page=0")
      ? Response(HttpStatusCode.OK, """
        {"pageCount":2,"items":[{"name":"live/a","ready":true,"readers":[
          {"type":"webRTCSession","id":"w"},{"type":"hlsSession","id":"h"},{"type":"rtspSession","id":"r"}]}]}
        """)
      : Response(HttpStatusCode.OK, """{"pageCount":2,"items":[{"name":"live/b","available":false,"readerCount":0}]}"""));

    var paths = await client.ListPaths(TestContext.Current.CancellationToken);

    Assert.Equal([("live/a", true, 3), ("live/b", false, 0)], paths.Select(p => (p.Name, p.Ready, p.Readers.Count)));
    Assert.Equal([true, true, false], paths[0].Readers.Select(r => r.IsListener));
    Assert.Equal(new MediaMtxReader(MediaMtxReader.WebRtc, "w"), paths[0].Readers[0]);
    Assert.Equal(["GET /v3/paths/list?itemsPerPage=500&page=0", "GET /v3/paths/list?itemsPerPage=500&page=1"], handler.Requests);
  }

  [Fact]
  public async Task IngestPorts_ReturnsThePortsOfSwitchedOnWays()
  {
    var (client, handler) = Create(_ => Response(HttpStatusCode.OK, """
      {"rtmp":true,"rtmpAddress":":1936","srt":false,"srtAddress":":8890"}
      """));

    var ports = await client.IngestPorts(TestContext.Current.CancellationToken);

    Assert.Equal(new MediaMtxIngestPorts(1936, null), ports);
    Assert.Equal(["GET /v3/config/global/get"], handler.Requests);
  }

  [Fact]
  public async Task Kick_EndsWebRtcAndHlsSessionsAndIgnoresEndedOnes()
  {
    var (client, handler) = Create(request => Response(request.RequestUri!.AbsolutePath.Contains("hls") ? HttpStatusCode.NotFound : HttpStatusCode.OK));

    await client.Kick(MediaMtxReader.WebRtc, "a", TestContext.Current.CancellationToken);
    await client.Kick(MediaMtxReader.Hls, "b", TestContext.Current.CancellationToken);

    Assert.Equal(["POST /v3/webrtcsessions/kick/a", "POST /v3/hlssessions/kick/b"], handler.Requests);
    await Assert.ThrowsAsync<ArgumentException>(() => client.Kick("rtspSession", "c", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task SetPath_AddsThePathIfItDoesNotExist()
  {
    var (client, handler) = Create(request => request.RequestUri!.AbsolutePath.Contains("replace") ? Response(HttpStatusCode.NotFound) : Response(HttpStatusCode.OK));

    await client.SetPath("live/a", new JsonObject { ["source"] = "publisher" }, TestContext.Current.CancellationToken);

    Assert.Equal(["POST /v3/config/paths/replace/live/a", "POST /v3/config/paths/add/live/a"], handler.Requests);
  }

  [Fact]
  public async Task DeletePath_IgnoresMissingPathsButFailsOnErrors()
  {
    var (missing, _) = Create(_ => Response(HttpStatusCode.NotFound));
    await missing.DeletePath("live/a", TestContext.Current.CancellationToken);

    var (failing, _) = Create(_ => Response(HttpStatusCode.InternalServerError));
    await Assert.ThrowsAsync<HttpRequestException>(() => failing.DeletePath("live/a", TestContext.Current.CancellationToken));
  }

  private static async Task<HttpContext> CallHook(IPAddress remote, string path = MediaMtxAuthEndpoint.Path, string method = "POST", string body = """{"action":"api"}""")
  {
    var services = new ServiceCollection();
    var options = new MediaMtxOptions { Host = "localhost" };
    services.AddSingleton(options);
    services.AddSingleton<ILogger<MediaMtxAuthorizer>>(NullLogger<MediaMtxAuthorizer>.Instance);
    var credentials = new MediaMtxCredentials();
    services.AddSingleton(credentials);
    services.AddSingleton(new MediaMtxAuthorizer(Mock.Of<ILivestreamRepository>(), Mock.Of<IAccessTokenValidator>(), Mock.Of<IAuthorizationClient>(), credentials, new MediaMtxOptions(),
      new LivestreamSessions(new MediaMtxOptions()), NullLogger<MediaMtxAuthorizer>.Instance));
    var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    context.Connection.RemoteIpAddress = remote;
    context.Connection.LocalPort = options.HookPort;
    context.Request.Method = method;
    context.Request.Path = path;
    context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body.Replace("PASSWORD", credentials.ApiPassword)));
    context.Response.Body = new MemoryStream();
    await new ApplicationBuilder(context.RequestServices).UseLivestreamInternalPorts(options).Build()(context);
    return context;
  }

  [Fact]
  public async Task Hook_AnswersOnlyMediaMtx()
  {
    Assert.Equal(StatusCodes.Status403Forbidden, (await CallHook(IPAddress.Parse("10.9.9.9"))).Response.StatusCode);
    Assert.Equal(StatusCodes.Status404NotFound, (await CallHook(IPAddress.Loopback, "/api/v2.0/media/record")).Response.StatusCode);
    Assert.Equal(StatusCodes.Status404NotFound, (await CallHook(IPAddress.Loopback, method: "GET")).Response.StatusCode);
  }

  [Theory]
  [InlineData("""{"action":"api","user":"mml-api","password":"PASSWORD"}""", StatusCodes.Status200OK)]
  [InlineData("""{"action":"api","user":"mml-api","password":"wrong"}""", StatusCodes.Status401Unauthorized)]
  [InlineData("not json", StatusCodes.Status401Unauthorized)]
  public async Task Hook_AnswersTheDecisionOfTheAuthorizer(string body, int status)
  {
    Assert.Equal(status, (await CallHook(IPAddress.Loopback, body: body)).Response.StatusCode);
  }
}
