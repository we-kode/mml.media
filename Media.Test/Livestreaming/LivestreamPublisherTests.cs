using Media.API.HostedServices;
using Media.API.Services.Livestreaming;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

public class LivestreamPublisherTests
{
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly LivestreamSecretProtector protector = new(new EphemeralDataProtectionProvider());
  private readonly MediaMtxCredentials credentials = new();
  private readonly LivestreamHlsProxy hlsProxy = new(5054);
  private readonly Dictionary<Guid, string> secrets = [];

  public LivestreamPublisherTests()
  {
    repository.Setup(r => r.LoadProtectedSecret(It.IsAny<Guid>())).Returns<Guid>(id => secrets.GetValueOrDefault(id));
  }

  private LivestreamPublisherFactory Factory() => new(
    repository.Object,
    protector,
    new LivestreamSourceValidator(new LivestreamOptions(), () => [(IPAddress.Parse("172.18.0.5"), 16)]),
    hlsProxy,
    credentials,
    new MediaMtxOptions(),
    Mock.Of<IServiceProvider>(),
    NullLogger<LivestreamPublisherFactory>.Instance);

  private LivestreamSettings Livestream(LivestreamSourceType type, LivestreamSource source, LivestreamSecret? secret = null, LivestreamKind kind = LivestreamKind.Audio)
  {
    var livestream = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = type, Source = source, Kind = kind, Enabled = true, HasSecret = secret != null };
    if (secret != null)
    {
      secrets[livestream.RecordId] = protector.Protect(secret);
    }

    return livestream;
  }

  private static int IndexOf(IReadOnlyList<string> arguments, string value) => arguments.ToList().IndexOf(value);

  [Theory]
  [InlineData(LivestreamSourceType.LocalInput, new[] { 2 }, "alsa", "pan=mono|c0=c1,aresample=async=1", "1")]
  [InlineData(LivestreamSourceType.VirtualInput, new[] { 1, 2 }, "pulse", "pan=stereo|c0=c0|c1=c1,aresample=async=1", "2")]
  public async Task Create_SoundCard_CapturesTheInputsAndSendsOpus(LivestreamSourceType type, int[] inputs, string format, string filter, string channels)
  {
    var livestream = Livestream(type, new LivestreamSource { Device = "hw:1,0", Inputs = [.. inputs] });

    var plan = (await Factory().Create(livestream, TestContext.Current.CancellationToken))!;

    var arguments = plan.Arguments;
    Assert.Equal(format, arguments[IndexOf(arguments, "-f") + 1]);
    Assert.Equal("hw:1,0", arguments[IndexOf(arguments, "-i") + 1]);
    Assert.Equal(filter, arguments[IndexOf(arguments, "-af") + 1]);
    Assert.Equal(channels, arguments[IndexOf(arguments, "-ac") + 1]);
    Assert.Equal("10", arguments[IndexOf(arguments, "-frame_duration") + 1]);
    Assert.Equal($"rtsp://mml-internal:{credentials.PathPassword(LivestreamPaths.Live(livestream.RecordId))}@wekode.mml.mediamtx:8554/live/{livestream.RecordId}", arguments[^1]);
    Assert.Null(plan.Input);
    Assert.DoesNotContain("-use_wallclock_as_timestamps", arguments);
  }

  [Fact]
  public async Task Create_InternetRadio_ReadsTheSourceThroughMediaWithoutCredentialsInTheArguments()
  {
    var livestream = Livestream(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "http://10.0.0.8:8000/live" }, new LivestreamSecret { Password = "radio-secret", Query = "token=t0ken" });

    var plan = (await Factory().Create(livestream, TestContext.Current.CancellationToken))!;

    Assert.Equal("pipe:0", plan.Arguments[IndexOf(plan.Arguments, "-i") + 1]);
    Assert.NotNull(plan.Input);
    Assert.DoesNotContain(plan.Arguments, a => a.Contains("radio-secret") || a.Contains("t0ken") || a.Contains("10.0.0.8"));
    Assert.Equal("line *** and ***", plan.Redact("line radio-secret and t0ken"));
    Assert.DoesNotContain(credentials.PathPassword(LivestreamPaths.Live(livestream.RecordId)), plan.Redact(string.Join(' ', plan.Arguments)));
  }

  [Fact]
  public async Task Create_HlsSource_ReadsThroughTheLoopbackProxy()
  {
    var livestream = Livestream(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "http://10.0.0.8/live/index.m3u8" }, new LivestreamSecret { Token = "t0ken" });

    var plan = (await Factory().Create(livestream, TestContext.Current.CancellationToken))!;

    var input = plan.Arguments[IndexOf(plan.Arguments, "-i") + 1];
    Assert.StartsWith("http://127.0.0.1:5054/hls/", input);
    Assert.EndsWith("/index.m3u8", input);
    Assert.DoesNotContain(plan.Arguments, a => a.Contains("t0ken"));
    Assert.NotNull(plan.Release);
  }

  [Fact]
  public async Task Create_EncoderSendingToMml_TranscodesItsIngestPathAndKeepsTheVideo()
  {
    var livestream = Livestream(LivestreamSourceType.RtspSrtRtmpPush, new LivestreamSource(), kind: LivestreamKind.Video);

    var plan = (await Factory().Create(livestream, TestContext.Current.CancellationToken))!;

    var ingest = LivestreamPaths.Ingest(livestream.RecordId);
    Assert.Equal($"rtsp://mml-internal:{credentials.PathPassword(ingest)}@wekode.mml.mediamtx:8554/{ingest}", plan.Arguments[IndexOf(plan.Arguments, "-i") + 1]);
    Assert.Equal("copy", plan.Arguments[IndexOf(plan.Arguments, "-c:v") + 1]);
    Assert.DoesNotContain(credentials.PathPassword(ingest), plan.Redact(string.Join(' ', plan.Arguments)));
  }

  [Theory]
  [InlineData("http://127.0.0.1/live")]
  [InlineData("http://172.18.0.2/live")]
  public async Task Create_ForbiddenSource_HasNoPlan(string url)
  {
    Assert.Null(await Factory().Create(Livestream(LivestreamSourceType.HttpPull, new LivestreamSource { Url = url }), TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Create_UndecryptableCredentials_HasNoPlan()
  {
    var livestream = Livestream(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "http://10.0.0.8/live" });
    livestream.HasSecret = true;
    secrets[livestream.RecordId] = new LivestreamSecretProtector(new EphemeralDataProtectionProvider()).Protect(new LivestreamSecret { Token = "t" });

    Assert.Null(await Factory().Create(livestream, TestContext.Current.CancellationToken));
  }

  [Theory]
  [InlineData(LivestreamSourceType.WebRtcPush)]
  [InlineData(LivestreamSourceType.ChannelServer)]
  [InlineData(LivestreamSourceType.IcecastPush)]
  public void HasPublisher_OnlyForSourcesMediaConnects(LivestreamSourceType type)
  {
    Assert.False(LivestreamPublisherFactory.HasPublisher(type));
  }

  [Fact]
  public async Task Publisher_ExitedProcess_IsStartedAgainWithGrowingWaits()
  {
    var starts = new List<DateTimeOffset>();
    using var stop = new CancellationTokenSource();
    var publisher = new LivestreamPublisher(
      Guid.NewGuid(),
      _ => Task.FromResult<PublisherPlan?>(new PublisherPlan(["-version"], null, line => line)),
      NullLogger.Instance,
      (_, _, _, _) =>
      {
        starts.Add(DateTimeOffset.UtcNow);
        return Task.FromResult(new FfmpegExit(1, false, ["error line"]));
      },
      (TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(200)));

    var run = publisher.Run(stop.Token);
    await Task.Delay(800, TestContext.Current.CancellationToken);
    await stop.CancelAsync();
    await run;

    Assert.InRange(starts.Count, 4, 8);
    Assert.True(starts[2] - starts[1] > starts[1] - starts[0] - TimeSpan.FromMilliseconds(20));
    Assert.Equal("error line", publisher.LastError);
    Assert.Equal(starts.Count, publisher.RestartsToday);
  }

  [Fact]
  public async Task Publisher_WithoutPlan_IsFailed()
  {
    using var stop = new CancellationTokenSource();
    var publisher = new LivestreamPublisher(Guid.NewGuid(), _ => Task.FromResult<PublisherPlan?>(null), NullLogger.Instance, backoff: (TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10)));

    var run = publisher.Run(stop.Token);
    await Task.Delay(100, TestContext.Current.CancellationToken);

    Assert.True(publisher.Failed);
    await stop.CancelAsync();
    await run;
  }

  private sealed class ManagerSetup
  {
    public Mock<ILivestreamRepository> Repository { get; } = new();
    public Mock<ILivestreamReconciler> Reconciler { get; } = new();
    public Mock<ILivestreamNotifier> Notifier { get; } = new();
    public List<LivestreamSettings> Livestreams { get; } = [];
    public List<Guid> Started { get; } = [];

    public LiveChannelManager Create()
    {
      Repository.Setup(r => r.LoadAll()).Returns(() => Livestreams);
      Reconciler.Setup(r => r.Status(It.IsAny<Guid>())).Returns(new LivestreamStatus(LivestreamState.Standby, 0, 0));
      Reconciler.Setup(r => r.IsConfigured(It.IsAny<string>())).Returns(true);
      return new LiveChannelManager(Repository.Object, Reconciler.Object, null!, Notifier.Object, NullLoggerFactory.Instance, settings =>
      {
        Started.Add(settings.RecordId);
        return new LivestreamPublisher(settings.RecordId, _ => Task.FromResult<PublisherPlan?>(null), NullLogger.Instance, backoff: (TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)));
      });
    }
  }

  [Fact]
  public void Manager_StartsSoundCardsAndOnDemandSourcesOnlyWithListeners()
  {
    var setup = new ManagerSetup();
    var soundCard = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.LocalInput, Enabled = true };
    var onDemand = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.HttpPull, Enabled = true, Source = new LivestreamSource { OnDemand = true } };
    var stopped = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.LocalInput };
    var pushed = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.WebRtcPush, Enabled = true };
    setup.Livestreams.AddRange([soundCard, onDemand, stopped, pushed]);
    var manager = setup.Create();
    var now = DateTimeOffset.UtcNow;

    manager.Update(now, TestContext.Current.CancellationToken);
    Assert.Equal([soundCard.RecordId], setup.Started);

    manager.Demand(onDemand.RecordId);
    manager.Update(now.AddSeconds(1), TestContext.Current.CancellationToken);
    Assert.Equal([soundCard.RecordId, onDemand.RecordId], setup.Started);

    manager.Update(now.AddSeconds(1) + LiveChannelManager.DemandTime, TestContext.Current.CancellationToken);
    Assert.Null(manager.Publisher(onDemand.RecordId));
    Assert.NotNull(manager.Publisher(soundCard.RecordId));
  }

  [Fact]
  public void Manager_OnDemandSourcesKeepRunningWhileAnAdminListens()
  {
    var setup = new ManagerSetup();
    var onDemand = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.HttpPull, Enabled = true, Source = new LivestreamSource { OnDemand = true } };
    setup.Livestreams.Add(onDemand);
    var manager = setup.Create();
    var played = true;
    setup.Reconciler.Setup(r => r.IsPlayed(LivestreamPaths.Live(onDemand.RecordId))).Returns(() => played);
    var now = DateTimeOffset.UtcNow;

    manager.Demand(onDemand.RecordId);
    manager.Update(now, TestContext.Current.CancellationToken);
    manager.Update(now + LiveChannelManager.DemandTime, TestContext.Current.CancellationToken);
    Assert.NotNull(manager.Publisher(onDemand.RecordId));

    played = false;
    manager.Update(now + LiveChannelManager.DemandTime + LiveChannelManager.IdleTime, TestContext.Current.CancellationToken);
    Assert.Null(manager.Publisher(onDemand.RecordId));
  }

  [Fact]
  public void Manager_TranscodesEncodersOnlyWhileTheySend()
  {
    var setup = new ManagerSetup();
    var encoder = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.RtspSrtRtmpPush, Enabled = true };
    setup.Livestreams.Add(encoder);
    var manager = setup.Create();
    var sending = false;
    setup.Reconciler.Setup(r => r.IsReady(LivestreamPaths.Ingest(encoder.RecordId))).Returns(() => sending);

    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    Assert.Empty(setup.Started);

    sending = true;
    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    Assert.NotNull(manager.Publisher(encoder.RecordId));

    sending = false;
    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    Assert.Null(manager.Publisher(encoder.RecordId));
  }

  [Fact]
  public void Manager_StartsPublishersOnlyAfterTheirPathIsConfigured()
  {
    var setup = new ManagerSetup();
    var soundCard = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.LocalInput, Enabled = true };
    setup.Livestreams.Add(soundCard);
    var manager = setup.Create();
    var configured = false;
    setup.Reconciler.Setup(r => r.IsConfigured(LivestreamPaths.Live(soundCard.RecordId))).Returns(() => configured);

    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    Assert.Null(manager.Publisher(soundCard.RecordId));

    configured = true;
    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    Assert.NotNull(manager.Publisher(soundCard.RecordId));
  }

  [Fact]
  public async Task Manager_StopChanged_StopsStoppedLivestreamsAtOnce()
  {
    var setup = new ManagerSetup();
    var stopped = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.LocalInput, Enabled = true };
    var kept = new LivestreamSettings { RecordId = Guid.NewGuid(), SourceType = LivestreamSourceType.LocalInput, Enabled = true };
    setup.Livestreams.AddRange([stopped, kept]);
    var manager = setup.Create();
    manager.Update(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

    stopped.Enabled = false;
    await manager.StopChanged();

    Assert.Null(manager.Publisher(stopped.RecordId));
    Assert.NotNull(manager.Publisher(kept.RecordId));
  }

  [Fact]
  public void HlsProxy_RewritesAllUrlsOfThePlaylist()
  {
    const string playlist = "#EXTM3U\n#EXT-X-KEY:METHOD=AES-128,URI=\"key.bin\"\n#EXT-X-MAP:URI=\"https://cdn.example/init.mp4\"\n#EXTINF:2.0,\nseg1.ts\n\nhttps://cdn.example/seg2.ts\n";

    var rewritten = hlsProxy.Rewrite(playlist, new Uri("https://radio.example/live/index.m3u8"), "SESSION");

    var lines = rewritten.Split('\n');
    Assert.All(lines.Where(l => l.Length > 0 && !l.StartsWith('#')), l => Assert.StartsWith("http://127.0.0.1:5054/hls/SESSION/", l));
    Assert.EndsWith("/seg1.ts", lines[4]);
    Assert.EndsWith("/seg2.ts", lines[6]);
    Assert.Contains("URI=\"http://127.0.0.1:5054/hls/SESSION/", lines[1]);
    Assert.EndsWith("/key.bin\"", lines[1]);
    Assert.DoesNotContain("radio.example", rewritten);
  }

  private sealed class RecordingHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
  {
    public HttpRequestMessage? Request { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Request = request;
      return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("data") });
    }
  }

  [Theory]
  [InlineData(null, null, "Basic dXNlcjpwYXNz", null)]
  [InlineData("X-Api-Key", null, null, "X-Api-Key")]
  [InlineData(null, "key", null, null)]
  public async Task SourceClient_SendsTheCredentialsOfTheSource(string? headerName, string? queryName, string? authorization, string? header)
  {
    var handler = new RecordingHandler();
    var source = new LivestreamSource { Url = "https://radio.example/live", HeaderName = headerName, QueryName = queryName };
    var secret = headerName == null && queryName == null ? new LivestreamSecret { Username = "user", Password = "pass" } : new LivestreamSecret { Token = "t0ken", Query = "sig=s" };

    using var response = await new LivestreamSourceClient(new HttpClient(handler)).Get(new Uri("https://radio.example/live"), source, secret, TestContext.Current.CancellationToken);

    Assert.Equal(authorization, handler.Request!.Headers.Authorization?.ToString());
    if (header != null)
    {
      Assert.Equal("t0ken", handler.Request.Headers.GetValues(header).Single());
    }

    if (queryName != null)
    {
      Assert.Equal("?sig=s&key=t0ken", handler.Request.RequestUri!.Query);
    }
  }

  [Fact]
  public async Task SourceClient_SendsNoCredentialsToOtherHosts()
  {
    var handler = new RecordingHandler();
    var source = new LivestreamSource { Url = "https://radio.example/live" };

    using var response = await new LivestreamSourceClient(new HttpClient(handler))
      .Get(new Uri("https://cdn.example/seg.ts"), source, new LivestreamSecret { Token = "t0ken", Query = "sig=s" }, TestContext.Current.CancellationToken);

    Assert.Null(handler.Request!.Headers.Authorization);
    Assert.Equal(string.Empty, handler.Request.RequestUri!.Query);
  }

  private sealed class RedirectHandler(Func<Uri, string?> redirect) : HttpMessageHandler
  {
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests.Add(request);
      var location = redirect(request.RequestUri!);
      var response = location == null
        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data") }
        : new HttpResponseMessage(HttpStatusCode.Found);
      if (location != null)
      {
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
      }

      return Task.FromResult(response);
    }
  }

  [Fact]
  public async Task SourceClient_FollowsRedirectsWithoutCredentialsForOtherHosts()
  {
    var handler = new RedirectHandler(url => url.Host switch
    {
      "radio.example" when url.AbsolutePath == "/live" => "/play",
      "radio.example" => "https://cdn.example/stream.mp3",
      _ => null,
    });
    var source = new LivestreamSource { Url = "https://radio.example/live" };

    using var response = await new LivestreamSourceClient(new HttpClient(handler))
      .Get(new Uri(source.Url), source, new LivestreamSecret { Token = "t0ken" }, TestContext.Current.CancellationToken);

    Assert.Equal(["https://radio.example/live", "https://radio.example/play", "https://cdn.example/stream.mp3"], handler.Requests.Select(r => r.RequestUri!.AbsoluteUri));
    Assert.Equal(["Bearer t0ken", "Bearer t0ken", null], handler.Requests.Select(r => r.Headers.Authorization?.ToString()));
    Assert.True(response.RequestMessage!.Options.TryGetValue(LivestreamSourceClient.RequestedUrl, out var answered));
    Assert.Equal("https://cdn.example/stream.mp3", answered.AbsoluteUri);
  }

  [Fact]
  public async Task SourceClient_RequestedUrlHasNoCredentialQuery()
  {
    var handler = new RedirectHandler(_ => null);
    var source = new LivestreamSource { Url = "https://radio.example/live.m3u8", QueryName = "key" };

    using var response = await new LivestreamSourceClient(new HttpClient(handler))
      .Get(new Uri(source.Url), source, new LivestreamSecret { Token = "t0ken" }, TestContext.Current.CancellationToken);

    Assert.Equal("?key=t0ken", handler.Requests.Single().RequestUri!.Query);
    Assert.True(response.RequestMessage!.Options.TryGetValue(LivestreamSourceClient.RequestedUrl, out var answered));
    Assert.Equal(string.Empty, answered.Query);
  }

  [Theory]
  [InlineData("ftp://radio.example/live")]
  [InlineData("https://internal.example/live")]
  public async Task SourceClient_RejectsRedirectsToForbiddenTargets(string target)
  {
    var validator = new Mock<ILivestreamSourceValidator>();
    validator.Setup(v => v.IsAllowedHost(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string host, CancellationToken _) => host != "internal.example");
    var handler = new RedirectHandler(url => url.Host == "radio.example" ? target : null);
    var source = new LivestreamSource { Url = "https://radio.example/start" };

    var error = await Assert.ThrowsAsync<SourceRequestException>(() => new LivestreamSourceClient(new HttpClient(handler), validator.Object)
      .Get(new Uri(source.Url), source, new LivestreamSecret(), TestContext.Current.CancellationToken));
    Assert.Equal(LivestreamTestReasons.ForbiddenTarget, error.Reason);
    Assert.Single(handler.Requests);
  }

  [Fact]
  public async Task SourceClient_StopsAfterTooManyRedirects()
  {
    var handler = new RedirectHandler(url => $"/hop{handlerHop(url) + 1}");
    var source = new LivestreamSource { Url = "https://radio.example/hop0" };

    var error = await Assert.ThrowsAsync<SourceRequestException>(() => new LivestreamSourceClient(new HttpClient(handler))
      .Get(new Uri(source.Url), source, new LivestreamSecret(), TestContext.Current.CancellationToken));
    Assert.Equal(LivestreamTestReasons.TooManyRedirects, error.Reason);
    Assert.Equal(LivestreamSourceClient.MaxRedirects + 1, handler.Requests.Count);

    static int handlerHop(Uri url) => int.Parse(url.AbsolutePath["/hop".Length..]);
  }

  [Theory]
  [InlineData(HttpStatusCode.Unauthorized, typeof(UnauthorizedAccessException))]
  [InlineData(HttpStatusCode.Found, typeof(HttpRequestException))]
  [InlineData(HttpStatusCode.NotFound, typeof(HttpRequestException))]
  public async Task SourceClient_RejectedRequests_Throw(HttpStatusCode status, Type exception)
  {
    var client = new LivestreamSourceClient(new HttpClient(new RecordingHandler(status)));

    await Assert.ThrowsAsync(exception, () => client.Get(new Uri("https://radio.example/live"), new LivestreamSource { Url = "https://radio.example/live" }, new LivestreamSecret(), TestContext.Current.CancellationToken));
  }
}
