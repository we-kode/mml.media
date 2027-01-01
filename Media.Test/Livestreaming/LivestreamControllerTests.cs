using Media.API.Contracts.Livestreaming;
using Media.API.Controllers.Livestreaming;
using Media.API.HostedServices;
using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Livestreaming;

public class LivestreamControllerTests
{
  private const string SourceUrl = "http://10.0.0.5:8000/live";
  private const string StoredPassword = "stored-password";
  private readonly Guid id = Guid.NewGuid();
  private readonly Guid group = Guid.NewGuid();
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new Mock<IAuthorizationClient>().GrantAll();
  private readonly Mock<ILivestreamSourceValidator> validator = new();
  private readonly Mock<IChannelServerClient> channelClient = new();
  private readonly Mock<ILivestreamReconciler> reconciler = new();
  private readonly Mock<IAudioDevices> devices = new();
  private readonly Mock<IMediaMtxClient> mediaMtx = new();
  private readonly LivestreamSecretProtector protector = new(new EphemeralDataProtectionProvider());
  private readonly LivestreamSettings settings;
  private LivestreamSettings? saved;
  private string? savedSecret;

  public LivestreamControllerTests()
  {
    reconciler.Setup(r => r.Status(It.IsAny<Guid>())).Returns(new LivestreamStatus(LivestreamState.Online, 3, 1));
    settings = new LivestreamSettings
    {
      RecordId = id,
      Title = "Live",
      SourceType = LivestreamSourceType.HttpPull,
      Source = new LivestreamSource { Url = SourceUrl },
      HasSecret = true,
      Enabled = true,
      Kind = LivestreamKind.Video,
      Groups = [new Group(group, "Group", false)],
    };
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.Load(id)).Returns(() => settings);
    repository.Setup(r => r.LoadAll()).Returns(() => [settings]);
    repository.Setup(r => r.LoadProtectedSecret(id)).Returns(() => protector.Protect(new LivestreamSecret { Username = "user", Password = StoredPassword }));
    repository
      .Setup(r => r.Update(It.IsAny<LivestreamSettings>(), It.IsAny<string?>()))
      .Callback<LivestreamSettings, string?>((value, secret) => (saved, savedSecret) = (value, secret))
      .Returns(Task.CompletedTask);
    authClient.Setup(a => a.GetGroups("client")).ReturnsAsync([group]);
  }

  private LivestreamController Create(string? role = "Admin")
  {
    var claims = new List<Claim> { new("sub", role == "Admin" ? TestEnvironment.AdminSubject : "client") };
    if (role != null)
    {
      claims.Add(new Claim(Claims.Role, role));
    }

    return new LivestreamController(new LivestreamService(repository.Object, validator.Object, devices.Object, channelClient.Object, reconciler.Object,
      new LiveChannelManager(repository.Object, reconciler.Object, null!, Mock.Of<ILivestreamNotifier>(), NullLoggerFactory.Instance),
      new LivestreamSourceTester(Mock.Of<IServiceProvider>(), devices.Object, new Media.Infrastructure.Services.Livestreaming.LivestreamSourceValidator(new LivestreamOptions())),
      new LivestreamSourceChanges(repository.Object, protector),
      mediaMtx.Object), authClient.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private static string Json(IActionResult result) => JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(result).Value);

  private static string? Code(IActionResult result) => JsonSerializer.SerializeToElement(Assert.IsType<ObjectResult>(result).Value).GetProperty("code").GetString();

  private LivestreamSecret? SavedSecret() => savedSecret == null ? null : protector.Unprotect(savedSecret);

  private static LivestreamChangeRequest Request(Guid? recordId, string? url = null) => new(recordId, "Live", url, []);

  [Fact]
  public async Task Capabilities_ForClient_ReturnsNoIngest()
  {
    var json = Json(await Create(role: null).Capabilities(TestContext.Current.CancellationToken));

    Assert.Equal("""{"whep":"/livestream/webrtc/live/{id}/whep","hls":"/livestream/hls/live/{id}/index.m3u8"}""", json);
    mediaMtx.Verify(m => m.IngestPorts(It.IsAny<CancellationToken>()), Times.Never);
  }

  [Fact]
  public async Task Capabilities_ForAdmin_ReturnsIngestWaysAndPorts()
  {
    mediaMtx.Setup(m => m.IngestPorts(It.IsAny<CancellationToken>())).ReturnsAsync(new MediaMtxIngestPorts(1935, null));

    var json = Json(await Create().Capabilities(TestContext.Current.CancellationToken));

    Assert.Contains("""
      "ingest":{"whip":"/livestream/webrtc/live/{id}/whip","icecast":"/livestream/ingest/{id}","rtmp":1935,"srt":null}
      """.Trim(), json);
  }

  [Fact]
  public async Task Capabilities_ForAdminWithoutMediaServer_ReturnsNoPorts()
  {
    mediaMtx.Setup(m => m.IngestPorts(It.IsAny<CancellationToken>())).ThrowsAsync(new System.Net.Http.HttpRequestException());

    var json = Json(await Create().Capabilities(TestContext.Current.CancellationToken));

    Assert.Contains("\"rtmp\":null,\"srt\":null", json);
  }

  [Fact]
  public async Task List_ForClientWithExcludedGroups_FiltersByTheVisibleGroups()
  {
    var other = Guid.NewGuid();
    authClient.Setup(a => a.GetGroups("client", true)).ReturnsAsync([group, other]);
    repository.Setup(r => r.List(null, true, It.IsAny<IList<Guid>>(), 0, 10)).Returns(new Application.Models.Livestreaming.Livestreams());

    await Create(null).List(null, 0, 10, [group]);

    repository.Verify(r => r.List(null, true, It.Is<IList<Guid>>(g => g.SequenceEqual(new[] { other })), 0, 10));
  }

  [Fact]
  public async Task Get_ForClientInGroup_ReturnsOnlyPublicFields()
  {
    repository.Setup(r => r.IsInGroup(id, It.Is<IList<Guid>>(g => g.Contains(group)))).Returns(true);

    var json = Json(await Create(null).Get(id));

    Assert.Contains("\"Title\":\"Live\"", json);
    Assert.Contains("\"Kind\":1", json);
    Assert.Contains(id.ToString(), json);
    Assert.DoesNotContain("Url", json);
    Assert.DoesNotContain("Source", json);
    Assert.DoesNotContain("Secret", json);
    Assert.Contains("\"Groups\":[]", json);
  }

  [Fact]
  public async Task Get_ForClientOfOtherGroup_ReturnsForbidden()
  {
    repository.Setup(r => r.IsInGroup(id, It.IsAny<IList<Guid>>())).Returns(false);

    Assert.IsType<ForbidResult>(await Create(null).Get(id));
  }

  [Fact]
  public async Task Get_ForAdmin_ReturnsSettingsWithoutCredentials()
  {
    var json = Json(await Create().Get(id));

    Assert.Contains(SourceUrl, json);
    Assert.Contains("\"HasSecret\":true", json);
    Assert.Contains("Groups", json);
    Assert.DoesNotContain(StoredPassword, json);
  }

  [Fact]
  public async Task Get_UnknownStream_ReturnsNotFound()
  {
    Assert.IsType<NotFoundResult>(await Create().Get(Guid.NewGuid()));
  }

  [Fact]
  public async Task Post_UrlOfOldAdminApp_CreatesInternetRadioWithEncryptedCredentials()
  {
    var result = Assert.IsType<OkObjectResult>(await Create().Post(Request(null, "https://radio:pa%24s@radio.example/live?token=abc&format=mp3"), CancellationToken.None));

    Assert.Equal(saved!.RecordId, System.Text.Json.JsonSerializer.SerializeToElement(result.Value).GetProperty("recordId").GetGuid());
    Assert.Equal(LivestreamSourceType.HttpPull, saved.SourceType);
    Assert.Equal("https://radio.example/live?format=mp3", saved.Source.Url);
    Assert.True(saved.Source.OnDemand);
    Assert.True(saved.Migrated);
    Assert.True(saved.Enabled);
    Assert.DoesNotContain("pa$s", savedSecret);
    var secret = SavedSecret()!;
    Assert.Equal(("radio", "pa$s", "token=abc"), (secret.Username, secret.Password, secret.Query));
  }

  [Fact]
  public async Task Post_EmptyUrlOfOldAdminApp_KeepsSourceAndCredentials()
  {
    settings.Enabled = false;

    await Create().Post(Request(id, ""), CancellationToken.None);

    Assert.Equal(SourceUrl, saved!.Source.Url);
    Assert.False(saved.Enabled);
    Assert.Equal(LivestreamKind.Video, saved.Kind);
    Assert.Equal(StoredPassword, SavedSecret()!.Password);
  }

  [Fact]
  public async Task Post_EmptyUrlForNewLivestream_IsRejected()
  {
    Assert.Equal(LivestreamErrors.InvalidUrl, Code(await Create().Post(Request(null), CancellationToken.None)));
    repository.Verify(r => r.Update(It.IsAny<LivestreamSettings>(), It.IsAny<string?>()), Times.Never);
  }

  [Fact]
  public async Task Post_EmptySecretFields_KeepStoredCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.HttpPull;
    request.Source = new LivestreamSource { Url = SourceUrl };
    request.Secret = new LivestreamSecret { Username = "other" };

    await Create().Post(request, CancellationToken.None);

    var secret = SavedSecret()!;
    Assert.Equal(("other", StoredPassword), (secret.Username, secret.Password));
    Assert.False(saved!.Migrated);
  }

  [Fact]
  public async Task Post_ChangedHost_DropsStoredCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.HttpPull;
    request.Source = new LivestreamSource { Url = "http://other.example/live" };

    await Create().Post(request, CancellationToken.None);

    Assert.Null(savedSecret);
  }

  [Fact]
  public async Task Post_ChangedHostWithNewPassword_StoresOnlyTheNewCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.HttpPull;
    request.Source = new LivestreamSource { Url = "http://other.example/live" };
    request.Secret = new LivestreamSecret { Password = "new" };

    await Create().Post(request, CancellationToken.None);

    var secret = SavedSecret()!;
    Assert.Equal((null, "new"), (secret.Username, secret.Password));
  }

  [Fact]
  public async Task Post_RemoveSecret_RemovesStoredCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.HttpPull;
    request.Source = new LivestreamSource { Url = SourceUrl };
    request.RemoveSecret = true;

    await Create().Post(request, CancellationToken.None);

    Assert.Null(savedSecret);
  }

  [Fact]
  public async Task Post_RemoveSecretWithNewToken_ReplacesAllCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.HttpPull;
    request.Source = new LivestreamSource { Url = SourceUrl };
    request.Secret = new LivestreamSecret { Token = "new" };
    request.RemoveSecret = true;

    await Create().Post(request, CancellationToken.None);

    var secret = SavedSecret()!;
    Assert.Equal((null, null, "new"), (secret.Username, secret.Password, secret.Token));
  }

  [Fact]
  public async Task RemoveSecret_RemovesTheCredentialsAtOnceAndAppliesTheSource()
  {
    Assert.IsType<OkResult>(await Create().RemoveSecret(id));
    repository.Verify(r => r.RemoveProtectedSecret(id));
    reconciler.Verify(r => r.Trigger());
    Assert.IsType<NotFoundResult>(await Create().RemoveSecret(Guid.NewGuid()));
    repository.Verify(r => r.RemoveProtectedSecret(It.IsAny<Guid>()), Times.Once);
  }

  [Theory]
  [InlineData(LivestreamSourceType.ChannelServer, LivestreamKind.Audio)]
  [InlineData(LivestreamSourceType.IcecastPush, LivestreamKind.Audio)]
  [InlineData(LivestreamSourceType.WebRtcPull, LivestreamKind.Video)]
  public async Task Post_AudioOnlySource_IsAlwaysAudio(LivestreamSourceType type, LivestreamKind kind)
  {
    var request = Request(id);
    request.SourceType = type;
    request.Source = new LivestreamSource { Url = "https://source.example/whep", Channel = "a" };
    request.Kind = LivestreamKind.Video;

    await Create().Post(request, CancellationToken.None);

    Assert.Equal(kind, saved!.Kind);
  }

  [Fact]
  public async Task RemovePushCredentials_RemovesTheHash()
  {
    Assert.IsType<OkResult>(await Create().RemovePushCredentials(id));
    repository.Verify(r => r.SetPushSecretHash(id, null));
    Assert.IsType<NotFoundResult>(await Create().RemovePushCredentials(Guid.NewGuid()));
  }

  [Fact]
  public async Task Post_PushSource_StoresNoSourceSettingsOrCredentials()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.WebRtcPush;
    request.Source = new LivestreamSource { Url = SourceUrl, Device = "hw:1,0" };
    request.Secret = new LivestreamSecret { Password = "secret" };

    await Create().Post(request, CancellationToken.None);

    Assert.Null(savedSecret);
    Assert.Null(saved!.Source.Url);
    Assert.Null(saved.Source.Device);
  }

  [Fact]
  public async Task Post_LocalInput_IsAlwaysAudio()
  {
    var request = Request(id);
    request.SourceType = LivestreamSourceType.LocalInput;
    request.Source = new LivestreamSource { Device = " hw:1,0 ", Inputs = [1, 2] };
    request.Kind = LivestreamKind.Video;

    await Create().Post(request, CancellationToken.None);

    Assert.Equal(LivestreamKind.Audio, saved!.Kind);
    Assert.Equal("hw:1,0", saved.Source.Device);
    Assert.Null(savedSecret);
  }

  [Fact]
  public async Task Post_InvalidSource_ReturnsErrorCode()
  {
    validator.Setup(v => v.Validate(It.IsAny<LivestreamSourceType>(), It.IsAny<LivestreamSource>(), It.IsAny<CancellationToken>())).ReturnsAsync(LivestreamErrors.ForbiddenHost);

    Assert.Equal(LivestreamErrors.ForbiddenHost, Code(await Create().Post(Request(null, "http://wekode.mml.db:5432"), CancellationToken.None)));
    repository.Verify(r => r.Update(It.IsAny<LivestreamSettings>(), It.IsAny<string?>()), Times.Never);
  }

  [Theory]
  [InlineData("hw:1,0", null)]
  [InlineData("hw:9,0", LivestreamErrors.UnknownDevice)]
  public async Task Test_SoundCard_ChecksTheDevice(string device, string? code)
  {
    devices.Setup(d => d.List()).Returns([new AudioDevice("hw:1,0", "USB", 2)]);
    var request = Request(null);
    request.SourceType = LivestreamSourceType.LocalInput;
    request.Source = new LivestreamSource { Device = device, Inputs = [1] };

    var result = Assert.IsType<OkObjectResult>(await Create().Test(request, CancellationToken.None));

    Assert.Equal(code, Assert.IsType<LivestreamTestResult>(result.Value).Code);
  }

  [Theory]
  [InlineData("mml.monitor", null)]
  [InlineData("hw:1,0", LivestreamErrors.UnknownDevice)]
  public async Task Test_VirtualSoundCard_ChecksTheSourceOfTheSoundServer(string device, string? code)
  {
    devices.Setup(d => d.List()).Returns([new AudioDevice("hw:1,0", "USB", 2)]);
    devices.Setup(d => d.ListVirtual(It.IsAny<CancellationToken>())).ReturnsAsync([new AudioDevice("mml.monitor", "Monitor of Null Output", null)]);
    var request = Request(null);
    request.SourceType = LivestreamSourceType.VirtualInput;
    request.Source = new LivestreamSource { Device = device, Inputs = [1, 2] };

    var result = Assert.IsType<OkObjectResult>(await Create().Test(request, CancellationToken.None));

    Assert.Equal(code, Assert.IsType<LivestreamTestResult>(result.Value).Code);
  }

  [Theory]
  [InlineData(false, "hw:1,0")]
  [InlineData(true, "mml.monitor")]
  public async Task Devices_ListsSoundCardsOrTheSourcesOfTheSoundServer(bool @virtual, string expected)
  {
    devices.Setup(d => d.List()).Returns([new AudioDevice("hw:1,0", "USB", 2)]);
    devices.Setup(d => d.ListVirtual(It.IsAny<CancellationToken>())).ReturnsAsync([new AudioDevice("mml.monitor", "Monitor of Null Output", null)]);

    var result = await Create().Devices(@virtual, CancellationToken.None);

    Assert.Equal([expected], result.Select(d => d.Device));
  }

  [Fact]
  public async Task Test_EncoderSendingToMml_IsNotTestable()
  {
    var request = Request(null);
    request.SourceType = LivestreamSourceType.IcecastPush;

    var result = Assert.IsType<OkObjectResult>(await Create().Test(request, CancellationToken.None));

    Assert.Equal(LivestreamErrors.NotTestable, Assert.IsType<LivestreamTestResult>(result.Value).Code);
  }

  [Fact]
  public async Task PushCredentials_ForPullSource_IsRejected()
  {
    Assert.Equal(LivestreamErrors.NoPushSource, Code(await Create().PushCredentials(id)));
  }

  [Fact]
  public async Task PushCredentials_StoresOnlyTheHashOfTheReturnedPassword()
  {
    settings.SourceType = LivestreamSourceType.IcecastPush;
    string? hash = null;
    repository.Setup(r => r.SetPushSecretHash(id, It.IsAny<string>())).Callback<Guid, string>((_, h) => hash = h).Returns(Task.CompletedTask);

    var credentials = Assert.IsType<PushCredentialsResponse>(Assert.IsType<OkObjectResult>(await Create().PushCredentials(id)).Value);

    Assert.Equal(LivestreamPushSecret.Username, credentials.Username);
    Assert.DoesNotContain(credentials.Password, hash);
    Assert.True(LivestreamPushSecret.Verify(credentials.Password, hash));
  }

  [Fact]
  public async Task StartAndStop_SetWhetherTheLivestreamIsEnabled()
  {
    await Create().Start(id);
    await Create().Stop(id);

    repository.Verify(r => r.SetEnabled(id, true));
    repository.Verify(r => r.SetEnabled(id, false));
    Assert.IsType<NotFoundResult>(await Create().Start(Guid.NewGuid()));
  }

  [Theory]
  [InlineData("http://10.0.0.5:8000", "stored-token")]
  [InlineData("http://other.example", null)]
  public async Task Channels_UsesStoredApiKeyOnlyForTheSameInstance(string url, string? expectedKey)
  {
    settings.SourceType = LivestreamSourceType.ChannelServer;
    repository.Setup(r => r.LoadProtectedSecret(id)).Returns(protector.Protect(new LivestreamSecret { Token = "stored-token" }));
    channelClient.Setup(c => c.List(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((new LivestreamChannels(), null));

    await Create().Channels(new LivestreamChannelsRequest { Url = url, RecordId = id }, null, cancellationToken: CancellationToken.None);

    channelClient.Verify(c => c.List(url, expectedKey, null, 0, Application.Constants.List.Take, It.IsAny<CancellationToken>()));
  }

  [Fact]
  public async Task Channels_ReturnsErrorOfTheInstance()
  {
    channelClient.Setup(c => c.List(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((null, LivestreamErrors.SourceUnauthorized));

    var result = Assert.IsType<ObjectResult>(await Create().Channels(new LivestreamChannelsRequest { Url = "http://channels.example" }, null, cancellationToken: CancellationToken.None));

    Assert.Equal(StatusCodes.Status502BadGateway, result.StatusCode);
    Assert.Equal(LivestreamErrors.SourceUnauthorized, Code(result));
  }

  [Theory]
  [InlineData(nameof(LivestreamController.Post))]
  [InlineData(nameof(LivestreamController.Start))]
  [InlineData(nameof(LivestreamController.Stop))]
  [InlineData(nameof(LivestreamController.PushCredentials))]
  [InlineData(nameof(LivestreamController.RemovePushCredentials))]
  [InlineData(nameof(LivestreamController.RemoveSecret))]
  [InlineData(nameof(LivestreamController.Devices))]
  [InlineData(nameof(LivestreamController.Channels))]
  [InlineData(nameof(LivestreamController.Test))]
  public void AdminActions_RequireTheAdminRole(string action)
  {
    var policies = typeof(LivestreamController).GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy);

    Assert.Contains(Roles.Admin, policies);
  }

  [Fact]
  public void StreamEndpoint_IsRemoved()
  {
    Assert.Null(typeof(LivestreamController).GetMethod("Stream"));
  }
}
