using Media.API.HostedServices;
using Media.API.Services.Livestreaming;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Services.Livestreaming;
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

namespace Media.Test.Livestreaming;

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
  private readonly Mock<ILivestreamNotifier> notifier = new();
  private readonly LivestreamSessions sessions = new(new MediaMtxOptions());
  private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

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
    notifier.Object,
    sessions,
    NullLogger<LivestreamReconciler>.Instance);

  private static MediaMtxPath Path(LivestreamSettings livestream, bool ready, params MediaMtxReader[] readers) =>
    new(LivestreamPaths.Live(livestream.RecordId), ready, readers);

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
  public async Task BuildPath_ChannelServer_UsesWhepWithApiKeyAndCheckedAddress()
  {
    var configuration = (await Build(Add(LivestreamSourceType.ChannelServer, "http://10.0.0.8:3000/", new LivestreamSecret { Token = "key" }, channel: "de")))!;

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
    configured.AddRange([LivestreamPaths.Live(stopped.RecordId), "live/unknown", "other"]);
    var reconciler = Create();

    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal([LivestreamPaths.Live(enabled.RecordId)], set.Keys);
    Assert.Equal([LivestreamPaths.Live(stopped.RecordId), "live/unknown"], deleted);

    configured.Clear();
    configured.Add(LivestreamPaths.Live(enabled.RecordId));
    set.Clear();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);
    Assert.Empty(set);
  }

  [Fact]
  public async Task Reconcile_AfterARestartOfMedia_KeepsUnchangedPathsOfMediaMtx()
  {
    var unchanged = Add(LivestreamSourceType.WebRtcPush);
    var changed = Add(LivestreamSourceType.IcecastPush);
    configured.AddRange([LivestreamPaths.Live(unchanged.RecordId), LivestreamPaths.Live(changed.RecordId)]);
    client.Setup(c => c.GetPath(LivestreamPaths.Live(unchanged.RecordId), It.IsAny<CancellationToken>()))
      .ReturnsAsync(JsonNode.Parse("""{"name":"live/x","source":"publisher","record":false}""")!.AsObject());
    client.Setup(c => c.GetPath(LivestreamPaths.Live(changed.RecordId), It.IsAny<CancellationToken>()))
      .ReturnsAsync(JsonNode.Parse("""{"source":"rtsp://old"}""")!.AsObject());

    await Create().Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal([LivestreamPaths.Live(changed.RecordId)], set.Keys);
  }

  [Fact]
  public async Task Reconcile_RejectedSource_FailsOnlyItsLivestreamAndRemovesItsPath()
  {
    var rejected = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    var working = Add(LivestreamSourceType.WebRtcPush);
    var stopped = Add(LivestreamSourceType.WebRtcPush, enabled: false);
    configured.AddRange([LivestreamPaths.Live(rejected.RecordId), LivestreamPaths.Live(stopped.RecordId)]);
    client.Setup(c => c.SetPath(LivestreamPaths.Live(rejected.RecordId), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new System.Net.Http.HttpRequestException("rejected", null, HttpStatusCode.BadRequest));
    var reconciler = Create();

    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Contains(LivestreamPaths.Live(working.RecordId), set.Keys);
    Assert.Equal([LivestreamPaths.Live(rejected.RecordId), LivestreamPaths.Live(stopped.RecordId)], deleted);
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

    Assert.Equal([LivestreamPaths.Live(livestream.RecordId)], set.Keys);
  }

  [Fact]
  public async Task Reconcile_ChangedSource_ReplacesThePath()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPull, "http://10.0.0.8/whep");
    configured.Add(LivestreamPaths.Live(livestream.RecordId));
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
    var publisherError = Add(LivestreamSourceType.LocalInput);
    client.Setup(c => c.ListPaths(It.IsAny<CancellationToken>())).ReturnsAsync(
      [Path(online, true, new(MediaMtxReader.WebRtc, "a"), new(MediaMtxReader.Hls, "b"), new("rtspSession", "c"))]);
    var reconciler = Create();
    reconciler.SetPublisherFailed(publisherError.RecordId, true);
    using var stop = new CancellationTokenSource();

    await reconciler.StartAsync(stop.Token);
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Equal(new LivestreamStatus(LivestreamState.Online, 2, 1), reconciler.Status(online.RecordId));
    Assert.Equal(LivestreamState.Connecting, reconciler.Status(offline.RecordId).State);
    Assert.Equal(LivestreamState.Standby, reconciler.Status(standby.RecordId).State);
    Assert.Equal(LivestreamState.Stopped, reconciler.Status(stopped.RecordId).State);
    Assert.Equal(LivestreamState.Error, reconciler.Status(error.RecordId).State);
    Assert.Equal(LivestreamState.Error, reconciler.Status(publisherError.RecordId).State);
  }

  [Fact]
  public async Task Status_ConnectingAndLostSources_BecomeOfflineAfterTheGrace()
  {
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    var reconciler = Create();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);
    var states = new List<LivestreamState>();
    void Update(bool ready, TimeSpan after)
    {
      reconciler.UpdateStatuses(ready ? [Path(livestream, true)] : [], Now + after);
      states.Add(reconciler.Status(livestream.RecordId).State);
    }

    Update(false, TimeSpan.Zero);
    Update(false, LivestreamReconciler.StateGrace);
    Update(true, TimeSpan.FromMinutes(1));
    Update(false, TimeSpan.FromMinutes(2));
    Update(false, TimeSpan.FromMinutes(2) + LivestreamReconciler.StateGrace);
    Update(true, TimeSpan.FromMinutes(3));

    Assert.Equal([LivestreamState.Connecting, LivestreamState.Offline, LivestreamState.Online, LivestreamState.SourceLost, LivestreamState.Offline, LivestreamState.Online], states);
  }

  [Fact]
  public async Task Status_Changes_AreSentOnlyWhenTheyChange()
  {
    var group = Guid.NewGuid();
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    livestream.Groups.Add(new Group(group, "group", false));
    var reconciler = Create();
    await reconciler.Reconcile(cancellationToken: TestContext.Current.CancellationToken);

    reconciler.UpdateStatuses([Path(livestream, true)], Now);
    reconciler.UpdateStatuses([Path(livestream, true)], Now.AddSeconds(1));
    reconciler.UpdateStatuses([Path(livestream, true, new MediaMtxReader(MediaMtxReader.WebRtc, "a"))], Now.AddSeconds(2));

    notifier.Verify(n => n.StatusChanged(livestream.RecordId, It.Is<IEnumerable<Guid>>(g => g.Single() == group), null,
      new LivestreamStatus(LivestreamState.Online, 0, 0)), Times.Once);
    notifier.Verify(n => n.StatusChanged(livestream.RecordId, It.IsAny<IEnumerable<Guid>>(), new LivestreamStatus(LivestreamState.Online, 0, 0),
      new LivestreamStatus(LivestreamState.Online, 1, 0)), Times.Once);
    notifier.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Sessions_OfClientsWithoutRights_AreKicked()
  {
    var group = Guid.NewGuid();
    var livestream = Add(LivestreamSourceType.WebRtcPush);
    livestream.Groups.Add(new Group(group, "group", false));
    var start = DateTimeOffset.UtcNow;
    sessions.Connect("connection", "client", false, [group], start);
    Assert.True(sessions.TryAdd("allowed", "webrtc", livestream.RecordId, "client", false, [group], start));
    Assert.True(sessions.TryAdd("revoked", "hls", livestream.RecordId, "other", false, [group], start));
    sessions.Connect("connection2", "other", false, [group], start);
    sessions.SetGroups("other", []);
    client.Setup(c => c.ListPaths(It.IsAny<CancellationToken>())).ReturnsAsync(
      [Path(livestream, true, new(MediaMtxReader.WebRtc, "allowed"), new(MediaMtxReader.Hls, "revoked"))]);
    var kicked = new List<string>();
    client.Setup(c => c.Kick(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Callback<string, string, CancellationToken>((type, id, _) => kicked.Add($"{type}:{id}"))
      .Returns(Task.CompletedTask);
    var reconciler = Create();

    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Equal([$"{MediaMtxReader.Hls}:revoked"], kicked);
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

    client.Verify(c => c.SetPath(LivestreamPaths.Live(livestream.RecordId), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()), Times.AtLeast(2));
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
    configured.Add(LivestreamPaths.Live(livestream.RecordId));
    var reconciler = Create();
    await reconciler.StartAsync(CancellationToken.None);
    await Task.Delay(300, TestContext.Current.CancellationToken);

    livestream.Enabled = false;
    reconciler.Trigger();
    await Task.Delay(300, TestContext.Current.CancellationToken);
    await reconciler.StopAsync(CancellationToken.None);

    Assert.Contains(LivestreamPaths.Live(livestream.RecordId), deleted);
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
