using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.API.Sockets;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Models;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Livestreaming;

public class LivestreamHubTests
{
  private readonly Guid id = Guid.NewGuid();
  private readonly Guid group = Guid.NewGuid();
  private readonly LivestreamSessions sessions = new(new MediaMtxOptions());
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new Mock<IAuthorizationClient>().GrantAll();
  private readonly LivestreamLevelReader levels = new(new MediaMtxCredentials(), new MediaMtxOptions(), NullLogger<LivestreamLevelReader>.Instance,
    (_, _, _, token) => Task.Delay(Timeout.Infinite, token).ContinueWith(_ => new FfmpegExit(null, false, []), TaskScheduler.Default));
  private readonly LivestreamSettings settings;

  public LivestreamHubTests()
  {
    settings = new LivestreamSettings { RecordId = id, Enabled = true, Groups = [new Group(group, "group", false)] };
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.Load(id)).Returns(() => settings);
    repository.Setup(r => r.IsInGroup(id, It.Is<IList<Guid>>(g => g.Contains(group)))).Returns(true);
    authClient.Setup(a => a.GetGroups("member", It.IsAny<bool>())).ReturnsAsync([group]);
    authClient.Setup(a => a.GetGroups("stranger", It.IsAny<bool>())).ReturnsAsync([Guid.NewGuid()]);
  }

  private LivestreamHub Hub(string subject, string role)
  {
    var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(Claims.Subject, subject), new Claim(Claims.Role, role)], "test"));
    var features = new FeatureCollection();
    features.Set<IHttpContextFeature>(new HttpContextFeature { HttpContext = new DefaultHttpContext { User = user } });
    var context = new Mock<HubCallerContext>();
    context.Setup(c => c.User).Returns(user);
    context.Setup(c => c.ConnectionId).Returns(subject);
    context.Setup(c => c.Items).Returns(new Dictionary<object, object?>());
    context.Setup(c => c.Features).Returns(features);
    return new LivestreamHub(sessions, authClient.Object, repository.Object, levels) { Context = context.Object, Groups = Mock.Of<IGroupManager>() };
  }

  private sealed class HttpContextFeature : IHttpContextFeature
  {
    public HttpContext? HttpContext { get; set; }
  }

  [Fact]
  public async Task SubscribeLevels_OnlyAdminsAndClientsOfTheGroupsOfAStartedLivestream()
  {
    await Hub(TestEnvironment.AdminSubject, Roles.Admin).SubscribeLevels(id);
    await Hub("member", Roles.Client).SubscribeLevels(id);
    await Assert.ThrowsAsync<HubException>(() => Hub("stranger", Roles.Client).SubscribeLevels(id));
    await Assert.ThrowsAsync<HubException>(() => Hub(TestEnvironment.AdminSubject, Roles.Admin).SubscribeLevels(Guid.NewGuid()));

    settings.Enabled = false;
    await Assert.ThrowsAsync<HubException>(() => Hub("member", Roles.Client).SubscribeLevels(id));
    Assert.True(levels.IsReading(id));
  }

  [Fact]
  public async Task Connect_RegistersAClientForItsGroupsUntilItDisconnects()
  {
    var hub = Hub("member", Roles.Client);

    await hub.OnConnectedAsync();
    Assert.Equal(["member"], sessions.Recipients([group]));

    await hub.OnDisconnectedAsync(null);
    Assert.Empty(sessions.Recipients([group]));
  }

  [Fact]
  public void Notifier_SendsListenersOnlyToAdminsAndStatesToTheGroups()
  {
    sessions.Connect("admin", "admin", true, [], DateTimeOffset.UtcNow);
    sessions.Connect("member", "member", false, [group], DateTimeOffset.UtcNow);
    sessions.Connect("stranger", "stranger", false, [Guid.NewGuid()], DateTimeOffset.UtcNow);
    var sent = new List<(string Method, string Connections)>();
    var clients = new Mock<IHubClients>();
    clients.Setup(c => c.Clients(It.IsAny<IReadOnlyList<string>>())).Returns<IReadOnlyList<string>>(connections =>
    {
      var proxy = new Mock<IClientProxy>();
      proxy.Setup(p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
        .Callback<string, object?[], CancellationToken>((method, _, _) => sent.Add((method, string.Join(',', connections.Order()))))
        .Returns(Task.CompletedTask);
      return proxy.Object;
    });
    var hub = new Mock<IHubContext<LivestreamHub>>();
    hub.Setup(h => h.Clients).Returns(clients.Object);
    using var notifier = new LivestreamNotifier(hub.Object, sessions, levels, NullLogger<LivestreamNotifier>.Instance);

    notifier.StatusChanged(id, [group], null, new LivestreamStatus(LivestreamState.Online, 2, 1));
    notifier.StatusChanged(id, [group], new LivestreamStatus(LivestreamState.Online, 2, 1), new LivestreamStatus(LivestreamState.Online, 3, 1));
    notifier.DiagnosticsChanged(id, 1, "error");

    Assert.Equal([
      (LivestreamEvents.StatusChanged, "admin,member"),
      (LivestreamEvents.ListenersChanged, "admin"),
      (LivestreamEvents.ListenersChanged, "admin"),
      (LivestreamEvents.DiagnosticsChanged, "admin"),
    ], sent);
  }
}
