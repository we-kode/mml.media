using Media.API.HostedServices;
using Media.API.Services;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models;
using Media.Application.Models.Options;
using Media.Application.Types;
using Media.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreams;

public class LivestreamReconcilerTests
{
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly Mock<IMediaMtxClient> client = new();
  private readonly LivestreamSecretProtector protector = new(new EphemeralDataProtectionProvider());
  private readonly LivestreamOptions options = new();
  private readonly List<LivestreamSettings> livestreams = [];
  private readonly Dictionary<Guid, string> secrets = [];
  private readonly List<string> configured = [];
  private readonly Dictionary<string, JsonObject> set = [];
  private readonly List<string> deleted = [];

  public LivestreamReconcilerTests()
  {
    repository.Setup(r => r.LoadAll()).Returns(() => livestreams);
    repository.Setup(r => r.LoadProtectedSecret(It.IsAny<Guid>())).Returns<Guid>(id => secrets.GetValueOrDefault(id));
    client.Setup(c => c.ListConfiguredPaths(It.IsAny<CancellationToken>())).ReturnsAsync(() => configured);
    client.Setup(c => c.SetPath(It.IsAny<string>(), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
      .Callback<string, JsonObject, CancellationToken>((name, configuration, _) => set[name] = configuration)
      .Returns(Task.CompletedTask);
    client.Setup(c => c.DeletePath(It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Callback<string, CancellationToken>((name, _) => deleted.Add(name))
      .Returns(Task.CompletedTask);
  }

  private LivestreamReconciler Create() => new(
    repository.Object,
    client.Object,
    protector,
    new LivestreamSourceValidator(options, () => [(IPAddress.Parse("172.18.0.5"), 16)]),
    new MediaMtxOptions(),
    NullLogger<LivestreamReconciler>.Instance);

  private LivestreamSettings Add(LivestreamSourceType type, string? url = null, LivestreamSecret? secret = null, bool enabled = true, string? channel = null)
  {
    var livestream = new LivestreamSettings
    {
      RecordId = Guid.NewGuid(),
      SourceType = type,
      Source = new LivestreamSource { Url = url, Channel = channel },
      Enabled = enabled,
      HasSecret = secret != null,
    };
    if (secret != null)
    {
      secrets[livestream.RecordId] = protector.Protect(secret);
    }

    livestreams.Add(livestream);
    return livestream;
  }

  private async Task<JsonObject?> Build(LivestreamSettings livestream) => await Create().BuildPath(livestream);

  [Theory]
  [InlineData(LivestreamSourceType.WebRtcPush)]
  [InlineData(LivestreamSourceType.IcecastPush)]
  [InlineData(LivestreamSourceType.RtspSrtRtmpPush)]
  [InlineData(LivestreamSourceType.LocalInput)]
  [InlineData(LivestreamSourceType.HttpPull)]
  public async Task BuildPath_PushAndPublisherSources_WaitForAPublisher(LivestreamSourceType type)
  {
    Assert.Equal("""{"source":"publisher"}""", (await Build(Add(type, "http://10.0.0.8/live")))!.ToJsonString());
  }

  [Fact]
  public async Task BuildPath_EcgStream_UsesWhepWithApiKeyAndCheckedAddress()
  {
    var configuration = (await Build(Add(LivestreamSourceType.EcgStream, "http://10.0.0.8:3000/", new LivestreamSecret { Token = "key" }, channel: "de")))!;

    Assert.Equal("whep://10.0.0.8:3000/whep/de", (string?)configuration["source"]);
    Assert.Equal("key", (string?)configuration["whepBearerToken"]);
  }

  [Fact]
  public async Task BuildPath_HttpsWhep_KeepsTheHostForTheCertificate()
  {
    var configuration = (await Build(Add(LivestreamSourceType.WebRtcPull, "https://10.0.0.9/live/whep")))!;

    Assert.Equal("wheps://10.0.0.9:443/live/whep", (string?)configuration["source"]);
    Assert.Null(configuration["whepBearerToken"]);
  }

  [Fact]
  public async Task BuildPath_Rtsp_InsertsCredentialsAndUsesTcp()
  {
    var configuration = (await Build(Add(LivestreamSourceType.RtspSrtPull, "rtsp://10.0.0.7:554/stream", new LivestreamSecret { Username = "cam", Password = "p@ss" })))!;

    Assert.Equal("rtsp://cam:p%40ss@10.0.0.7:554/stream", (string?)configuration["source"]);
    Assert.Equal("tcp", (string?)configuration["rtspTransport"]);
  }

  [Fact]
  public async Task BuildPath_Srt_InsertsThePassphrase()
  {
    var configuration = (await Build(Add(LivestreamSourceType.RtspSrtPull, "srt://10.0.0.7:9000?streamid=live", new LivestreamSecret { Password = "very secret" })))!;

    Assert.Equal("srt://10.0.0.7:9000/?streamid=live&passphrase=very%20secret", (string?)configuration["source"]);
  }

  [Fact]
  public async Task BuildPath_AppendsTheStoredCredentialParameters()
  {
    var configuration = (await Build(Add(LivestreamSourceType.RtspSrtPull, "rtsp://10.0.0.7:554/stream?profile=1", new LivestreamSecret { Query = "token=t&sig=s" })))!;

    Assert.Equal("rtsp://10.0.0.7:554/stream?profile=1&token=t&sig=s", (string?)configuration["source"]);
  }

  [Theory]
  [InlineData("http://127.0.0.1/whep")]
  [InlineData("http://172.18.0.2/whep")]
  [InlineData("http://wekode.mml.db/whep")]
  [InlineData("http://encoder.invalid/whep")]
  public async Task BuildPath_ForbiddenOrUnresolvableHost_IsNotConfigured(string url)
  {
    Assert.Null(await Build(Add(LivestreamSourceType.WebRtcPull, url)));
  }

  [Fact]
  public async Task BuildPath_HostResolvingToForbiddenAddressAfterSaving_IsNotConfigured()
  {
    options.DeniedHosts.Add("rebound.example");

    Assert.Null(await Build(Add(LivestreamSourceType.WebRtcPull, "http://rebound.example/whep")));
  }

  [Fact]
  public async Task BuildPath_UndecryptableCredentials_IsNotConfigured()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    livestream.HasSecret = true;
    secrets[livestream.RecordId] = new LivestreamSecretProtector(new EphemeralDataProtectionProvider()).Protect(new LivestreamSecret { Token = "t" });

    Assert.Null(await Build(livestream));
  }

  [Fact]
  public async Task Reconcile_AddsEnabledRemovesOthersAndSkipsUnchanged()
  {
    var enabled = Add(LivestreamSourceType.WebRtcPush);
    var stopped = Add(LivestreamSourceType.WebRtcPush, enabled: false);
    configured.AddRange([MediaMtxAuthorizer.PathOf(stopped.RecordId), "live/unknown", "other"]);
    var reconciler = Create();

    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal([MediaMtxAuthorizer.PathOf(enabled.RecordId)], set.Keys);
    Assert.Equal([MediaMtxAuthorizer.PathOf(stopped.RecordId), "live/unknown"], deleted);

    configured.Clear();
    configured.Add(MediaMtxAuthorizer.PathOf(enabled.RecordId));
    set.Clear();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);
    Assert.Empty(set);
  }

  [Fact]
  public async Task Reconcile_RejectedSource_FailsOnlyItsLivestreamAndRemovesItsPath()
  {
    var rejected = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    var working = Add(LivestreamSourceType.WebRtcPush);
    var stopped = Add(LivestreamSourceType.WebRtcPush, enabled: false);
    configured.AddRange([MediaMtxAuthorizer.PathOf(rejected.RecordId), MediaMtxAuthorizer.PathOf(stopped.RecordId)]);
    client.Setup(c => c.SetPath(MediaMtxAuthorizer.PathOf(rejected.RecordId), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new System.Net.Http.HttpRequestException("rejected", null, HttpStatusCode.BadRequest));
    var reconciler = Create();

    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Contains(MediaMtxAuthorizer.PathOf(working.RecordId), set.Keys);
    Assert.Equal([MediaMtxAuthorizer.PathOf(rejected.RecordId), MediaMtxAuthorizer.PathOf(stopped.RecordId)], deleted);
  }

  [Fact]
  public async Task Reconcile_ServerError_IsNotTreatedAsRejectedSource()
  {
    Add(LivestreamSourceType.WebRtcPush);
    client.Setup(c => c.SetPath(It.IsAny<string>(), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new System.Net.Http.HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable));

    await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => Create().Reconcile(cancellationToken: TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Reconcile_AfterRestartOfMediaMtx_AddsThePathsAgain()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    var reconciler = Create();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);
    set.Clear();

    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal([MediaMtxAuthorizer.PathOf(livestream.RecordId)], set.Keys);
  }

  [Fact]
  public async Task Reconcile_ChangedSource_ReplacesThePath()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    configured.Add(MediaMtxAuthorizer.PathOf(livestream.RecordId));
    var reconciler = Create();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);
    set.Clear();

    livestream.Source.Url = "http://10.0.0.9/whep";
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal("whep://10.0.0.9:80/whep", (string?)set.Single().Value["source"]);
  }

  [Fact]
  public async Task Status_FollowsTheStateOfThePaths()
  {
    var online = Add(LivestreamSourceType.WebRtcPush);
    var offline = Add(LivestreamSourceType.WebRtcPush);
    var standby = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    standby.Source.OnDemand = true;
    var stopped = Add(LivestreamSourceType.WebRtcPush, enabled: false);
    var error = Add(LivestreamSourceType.WebRtcPull, "http://127.0.0.1/whep");
    client.Setup(c => c.ListPaths(It.IsAny<CancellationToken>())).ReturnsAsync([new MediaMtxPath(MediaMtxAuthorizer.PathOf(online.RecordId), true, 3)]);
    var reconciler = Create();
    using var stop = new CancellationTokenSource();

    await reconciler.StartAsync(stop.Token);
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Equal(new LivestreamStatus(LivestreamState.Online, 3), reconciler.Status(online.RecordId));
    Assert.Equal(LivestreamState.Offline, reconciler.Status(offline.RecordId).State);
    Assert.Equal(LivestreamState.Standby, reconciler.Status(standby.RecordId).State);
    Assert.Equal(LivestreamState.Stopped, reconciler.Status(stopped.RecordId).State);
    Assert.Equal(LivestreamState.Error, reconciler.Status(error.RecordId).State);
  }

  [Fact]
  public async Task Status_PathMissingAfterFastRestart_AddsThePathAgain()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    client.Setup(c => c.ListPaths(It.IsAny<CancellationToken>())).ReturnsAsync([]);
    var reconciler = Create();

    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(1500, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    client.Verify(c => c.SetPath(MediaMtxAuthorizer.PathOf(livestream.RecordId), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()), Times.AtLeast(2));
  }

  [Fact]
  public async Task WithoutStartedLivestreams_MediaMtxIsNotQueried()
  {
    var stopped = Add(LivestreamSourceType.WebRtcPush, enabled: false);
    var reconciler = Create();

    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(1500, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    client.Verify(c => c.ListPaths(It.IsAny<CancellationToken>()), Times.Never);
    client.Verify(c => c.ListConfiguredPaths(It.IsAny<CancellationToken>()), Times.Never);
    Assert.Equal(LivestreamState.Stopped, reconciler.Status(stopped.RecordId).State);
  }

  [Fact]
  public async Task Trigger_AfterStoppingTheLastLivestream_RemovesItsPath()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    configured.Add(MediaMtxAuthorizer.PathOf(livestream.RecordId));
    var reconciler = Create();
    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(300, TestContext.Current.CancellationToken);

    livestream.Enabled = false;
    reconciler.Trigger();
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Contains(MediaMtxAuthorizer.PathOf(livestream.RecordId), deleted);
  }

  [Fact]
  public async Task Status_WhileMediaMtxIsNotReachable_IsOffline()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    client.Setup(c => c.ListConfiguredPaths(It.IsAny<CancellationToken>())).ThrowsAsync(new System.Net.Http.HttpRequestException("down"));
    var reconciler = Create();

    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Equal(LivestreamState.Offline, reconciler.Status(livestream.RecordId).State);
  }
}
