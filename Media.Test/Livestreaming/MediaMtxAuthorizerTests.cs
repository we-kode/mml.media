using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Livestreaming;

public class MediaMtxAuthorizerTests
{
  private sealed class FixedTime(DateTimeOffset now) : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => now;
  }

  private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
  private readonly Guid id = Guid.NewGuid();
  private readonly Guid group = Guid.NewGuid();
  private readonly string pushPassword = LivestreamPushSecret.Generate();
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly Mock<IAccessTokenValidator> tokens = new();
  private readonly Mock<IAuthorizationClient> authClient = new Mock<IAuthorizationClient>().GrantAll();
  private readonly Mock<ILivestreamDemand> demand = new();
  private readonly MediaMtxCredentials credentials = new();
  private readonly LivestreamSessions sessions = new(new MediaMtxOptions());
  private readonly LivestreamSettings settings;
  private readonly string ip = $"10.1.{Random.Shared.Next(255)}.{Random.Shared.Next(255)}";

  public MediaMtxAuthorizerTests()
  {
    settings = new LivestreamSettings { RecordId = id, SourceType = LivestreamSourceType.WebRtcPush, Enabled = true };
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.Load(id)).Returns(() => settings);
    repository.Setup(r => r.LoadPushSecretHash(id)).Returns(LivestreamPushSecret.Hash(pushPassword));
    repository.Setup(r => r.IsInGroup(id, It.Is<IList<Guid>>(g => g.Contains(group)))).Returns(true);
    tokens.Setup(t => t.Validate("client-token", It.IsAny<CancellationToken>())).ReturnsAsync(User("client", Roles.Client));
    tokens.Setup(t => t.Validate("other-token", It.IsAny<CancellationToken>())).ReturnsAsync(User("other", Roles.Client));
    tokens.Setup(t => t.Validate("admin-token", It.IsAny<CancellationToken>())).ReturnsAsync(User(TestEnvironment.AdminSubject, Roles.Admin));
    authClient.Setup(a => a.GetGroups("client", It.IsAny<bool>())).ReturnsAsync([group]);
    authClient.Setup(a => a.GetGroups("other", It.IsAny<bool>())).ReturnsAsync([Guid.NewGuid()]);
  }

  private static ClaimsPrincipal User(string subject, string role) =>
    new(new ClaimsIdentity([new Claim(Claims.Subject, subject), new Claim(Claims.Role, role)], "test"));

  private Task<(bool Allowed, DateTimeOffset? ExpireAt)> Authorize(
    string action, string? user = null, string? password = null, string? token = null, string? path = null, DateTimeOffset? now = null) =>
    new MediaMtxAuthorizer(repository.Object, tokens.Object, authClient.Object, credentials, new MediaMtxOptions(), sessions, NullLogger<MediaMtxAuthorizer>.Instance, demand.Object, new FixedTime(now ?? Now))
      .Authorize(new MediaMtxAuthRequest
      {
        Action = action, User = user, Password = password, Token = token, Path = path ?? LivestreamPaths.Live(id), Ip = ip, Protocol = "webrtc", Id = Guid.NewGuid().ToString(),
      });

  [Fact]
  public async Task Read_MoreSessionsThanAllowed_RejectsFurtherSessionsOfClientsButNotOfAdmins()
  {
    Assert.True((await Authorize("read", token: "client-token")).Allowed);
    Assert.True((await Authorize("read", token: "client-token")).Allowed);
    Assert.False((await Authorize("read", token: "client-token")).Allowed);
    for (var i = 0; i < 5; i++)
    {
      Assert.True((await Authorize("read", token: "admin-token")).Allowed);
    }
  }

  [Fact]
  public async Task Read_ClientWithoutHubConnectionAfterTheGrace_IsRejectedUntilItConnects()
  {
    Assert.True((await Authorize("read", token: "client-token")).Allowed);
    var later = Now + LivestreamSessions.LeaseGrace + TimeSpan.FromSeconds(1);

    Assert.False((await Authorize("read", token: "client-token", now: later)).Allowed);
    sessions.Connect("connection", "client", false, [group], later);
    Assert.True((await Authorize("read", token: "client-token", now: later)).Allowed);
  }

  [Fact]
  public async Task Api_OnlyWithTheApiCredentialsOfMedia()
  {
    Assert.True((await Authorize("api", MediaMtxCredentials.ApiUser, credentials.ApiPassword, path: "")).Allowed);
    Assert.False((await Authorize("api", MediaMtxCredentials.ApiUser, "wrong", path: "")).Allowed);
    Assert.False((await Authorize("api", "admin", credentials.ApiPassword, path: "")).Allowed);
    Assert.False((await Authorize("api")).Allowed);
  }

  [Theory]
  [InlineData("playback")]
  [InlineData("metrics")]
  [InlineData("pprof")]
  [InlineData("")]
  public async Task OtherActions_AreRejected(string action)
  {
    Assert.False((await Authorize(action, token: "admin-token")).Allowed);
  }

  [Fact]
  public async Task Read_ByClientInGroup_EndsAfterTheMaximumSession()
  {
    var (allowed, expireAt) = await Authorize("read", token: "client-token");

    Assert.True(allowed);
    Assert.Equal(Now.AddHours(24), expireAt);
  }

  [Fact]
  public async Task Read_TokenAsPassword_IsAccepted()
  {
    Assert.True((await Authorize("read", "any", "client-token")).Allowed);
  }

  [Fact]
  public async Task Read_ByAdmin_IsAllowedWithoutGroup()
  {
    Assert.True((await Authorize("read", token: "admin-token")).Allowed);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("invalid-token")]
  [InlineData("other-token")]
  public async Task Read_WithoutValidTokenOrOfOtherGroup_IsRejected(string? token)
  {
    Assert.False((await Authorize("read", token: token)).Allowed);
  }

  [Fact]
  public async Task Read_OfStoppedLivestream_IsRejected()
  {
    settings.Enabled = false;

    Assert.False((await Authorize("read", token: "admin-token")).Allowed);
  }

  [Theory]
  [InlineData("live/not-a-guid")]
  [InlineData("other/path")]
  [InlineData("live/00000000-0000-0000-0000-000000000001")]
  public async Task InvalidOrUnknownPaths_AreRejected(string path)
  {
    Assert.False((await Authorize("read", token: "admin-token", path: path)).Allowed);
  }

  [Fact]
  public async Task Read_UpperCaseVariantOfThePath_IsRejected()
  {
    Assert.False((await Authorize("read", token: "admin-token", path: LivestreamPaths.Live(id).ToUpperInvariant())).Allowed);
  }

  [Theory]
  [InlineData(null, false)]
  [InlineData("source", false)]
  [InlineData(null, true)]
  public async Task Publish_WithThePushCredentials_IsAllowed(string? user, bool asToken)
  {
    var result = asToken ? await Authorize("publish", user, token: pushPassword) : await Authorize("publish", user, pushPassword);

    Assert.True(result.Allowed);
    Assert.Null(result.ExpireAt);
  }

  [Fact]
  public async Task Publish_WithWrongPasswordOtherUserOrToPullSource_IsRejected()
  {
    Assert.False((await Authorize("publish", "source", "wrong")).Allowed);
    Assert.False((await Authorize("publish", "admin", pushPassword)).Allowed);
    Assert.False((await Authorize("publish", token: "admin-token")).Allowed);

    settings.SourceType = LivestreamSourceType.ChannelServer;
    Assert.False((await Authorize("publish", "source", pushPassword)).Allowed);
  }

  [Fact]
  public async Task Publish_EncodersSendOnlyToThePathOfTheirSourceType()
  {
    var ingest = LivestreamPaths.Ingest(id);
    Assert.False((await Authorize("publish", "source", pushPassword, path: ingest)).Allowed);

    settings.SourceType = LivestreamSourceType.RtspSrtRtmpPush;
    Assert.True((await Authorize("publish", "source", pushPassword, path: ingest)).Allowed);
    Assert.False((await Authorize("publish", "source", pushPassword)).Allowed);
    Assert.False((await Authorize("read", token: "admin-token", path: ingest)).Allowed);
    Assert.True((await Authorize("read", MediaMtxCredentials.InternalUser, credentials.PathPassword(ingest), path: ingest)).Allowed);
  }

  [Fact]
  public async Task Read_OfOnDemandSource_ConnectsTheSource()
  {
    settings.SourceType = LivestreamSourceType.HttpPull;
    settings.Source = new LivestreamSource { Url = "http://10.0.0.8/live", OnDemand = true };

    Assert.True((await Authorize("read", token: "client-token")).Allowed);
    Assert.False((await Authorize("read", token: "other-token")).Allowed);

    demand.Verify(d => d.Demand(id), Times.Once);
  }

  [Fact]
  public async Task Internal_CredentialsAreOnlyValidForTheirPath()
  {
    var path = LivestreamPaths.Live(id);
    var other = Guid.NewGuid();
    repository.Setup(r => r.Exists(other)).Returns(true);
    repository.Setup(r => r.Load(other)).Returns(new LivestreamSettings { RecordId = other, SourceType = LivestreamSourceType.WebRtcPush, Enabled = true });

    Assert.True((await Authorize("publish", MediaMtxCredentials.InternalUser, credentials.PathPassword(path))).Allowed);
    Assert.True((await Authorize("read", MediaMtxCredentials.InternalUser, credentials.PathPassword(path))).Allowed);
    Assert.False((await Authorize("publish", MediaMtxCredentials.InternalUser, credentials.PathPassword(path), path: LivestreamPaths.Live(other))).Allowed);
    Assert.False((await Authorize("publish", MediaMtxCredentials.InternalUser, new MediaMtxCredentials().PathPassword(path))).Allowed);
  }

  [Fact]
  public async Task InternalCredentials_AreNotLimited()
  {
    var path = LivestreamPaths.Live(id);
    for (var i = 0; i < MediaMtxAuthorizer.RequestsPerMinute; i++)
    {
      await Authorize("read", token: "client-token");
    }

    Assert.True((await Authorize("publish", MediaMtxCredentials.InternalUser, credentials.PathPassword(path))).Allowed);
  }

  [Theory]
  [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
  [InlineData("2001:db8:1:2:bbbb::2", "2001:db8:1:2::/64")]
  [InlineData("::ffff:10.1.2.3", "10.1.2.3")]
  [InlineData("10.1.2.3", "10.1.2.3")]
  [InlineData(null, "")]
  public void Partition_LimitsIpv6PerNetwork(string? ip, string expected)
  {
    Assert.Equal(expected, MediaMtxAuthorizer.Partition(ip));
  }

  [Fact]
  public async Task ManyRequestsOfOneAddress_AreRejected()
  {
    for (var i = 0; i < MediaMtxAuthorizer.RequestsPerMinute; i++)
    {
      await Authorize("read", token: "client-token");
    }

    Assert.False((await Authorize("read", token: "client-token")).Allowed);
  }
}
