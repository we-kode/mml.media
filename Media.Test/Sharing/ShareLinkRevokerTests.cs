using Media.API.Services.ClientAccess;
using Media.API.Services.Sharing;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.Sharing;
using Messages.Events;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Sharing;

public class ShareLinkRevokerTests
{
  private readonly Mock<IShareLinkRepository> links = new();
  private readonly Mock<IShareRuleRepository> rules = new();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<IAuthorizationClient> auth = new Mock<IAuthorizationClient>().GrantAll();
  private readonly List<Guid> groups = [Guid.NewGuid()];
  private readonly Guid allowed = Guid.NewGuid();
  private readonly Guid forbidden = Guid.NewGuid();
  private readonly Guid deleted = Guid.NewGuid();
  private IList<Guid>? revoked;

  public ShareLinkRevokerTests()
  {
    auth.Setup(a => a.GetGroups("client", false)).ReturnsAsync(groups);
    records.Setup(r => r.GetExistingIds(It.IsAny<IEnumerable<Guid>>()))
      .Returns((IEnumerable<Guid> ids) => [.. ids.Where(id => id != deleted)]);
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), groups))
      .Returns((IEnumerable<Guid> ids, IList<Guid> _) => [.. ids.Where(id => id == allowed)]);
    links.Setup(l => l.Revoke(It.IsAny<IList<Guid>>()))
      .Callback((IList<Guid> ids) => revoked = ids)
      .Returns(Task.CompletedTask);
  }

  private ShareLinkRevoker Create() => new(links.Object, rules.Object, records.Object, auth.Object);

  private static ShareLink Link(params Guid[] ids) => new() { Id = Guid.NewGuid(), CreatedBy = "client", RecordIds = ids };

  [Theory]
  [InlineData(true, true)]
  [InlineData(null, true)]
  [InlineData(false, false)]
  public async Task KeepIfAllowed_RevokesLinksOfDeletedAdmins(bool? exists, bool kept)
  {
    auth.Setup(a => a.AdminExists(7)).ReturnsAsync(exists);

    Assert.Equal(kept, await Create().KeepIfAllowed(new ShareLink { Id = Guid.NewGuid(), CreatedBy = "7", CreatedByAdmin = true, RecordIds = [allowed] }));

    links.Verify(l => l.DeleteOfAdmin("7"), kept ? Times.Never : Times.Once);
  }

  [Fact]
  public async Task PermissionsChanged_RevokesOnlyLinksOfDeletedAdmins()
  {
    auth.Setup(a => a.AdminExists(7)).ReturnsAsync(false);
    auth.Setup(a => a.AdminExists(8)).ReturnsAsync(true);
    var handler = new ShareLinkRevocationHandler(Create());

    await handler.Handle(new AdminPermissionsChanged(7));
    await handler.Handle(new AdminPermissionsChanged(8));
    await handler.Handle(new AdminPermissionsChanged(null));

    links.Verify(l => l.DeleteOfAdmin(It.IsAny<string>()), Times.Once);
    links.Verify(l => l.DeleteOfAdmin("7"), Times.Once);
  }

  [Fact]
  public async Task RevokeUnallowed_RevokesOnlyLinksWithRecordsTheCreatorMayNotShare()
  {
    var keep = Link(allowed, deleted);
    var revoke = Link(allowed, forbidden);
    links.Setup(l => l.GetActiveOfClients(null, It.IsAny<DateTime>())).Returns([keep, revoke]);

    await Create().RevokeUnallowed();

    Assert.Equal([revoke.Id], revoked);
  }

  [Fact]
  public async Task RevokeUnallowed_KeepsLinksIfTheRightsCanNotBeLoaded()
  {
    auth.Setup(a => a.GetGroups("client", false)).ReturnsAsync((List<Guid>?)null);
    links.Setup(l => l.GetActiveOfClients("client", It.IsAny<DateTime>())).Returns([Link(forbidden)]);

    await Create().RevokeUnallowed("client");

    links.Verify(l => l.Revoke(It.IsAny<IList<Guid>>()), Times.Never);
  }

  [Fact]
  public async Task RevokeUnallowed_RevokesLinksOfDeletedClients()
  {
    auth.Setup(a => a.GetGroups("client", false)).ReturnsAsync([]);
    var link = Link(allowed);
    links.Setup(l => l.GetActiveOfClients("client", It.IsAny<DateTime>())).Returns([link]);
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.Is<IList<Guid>>(g => g.Count == 0))).Returns([]);

    await Create().RevokeUnallowed("client");

    Assert.Equal([link.Id], revoked);
  }

  [Fact]
  public async Task KeepIfAllowed_ChecksClientLinksAndKeepsAdminLinks()
  {
    var admin = Link(forbidden);
    admin.CreatedByAdmin = true;
    var client = Link(forbidden);

    Assert.True(await Create().KeepIfAllowed(admin));
    Assert.True(await Create().KeepIfAllowed(Link(allowed)));
    Assert.False(await Create().KeepIfAllowed(client));
    Assert.Equal([client.Id], revoked);
  }

  [Fact]
  public async Task KeepIfAllowed_UsesCachedGroupsOnlyIfRequested()
  {
    auth.Setup(a => a.GetGroups("client", true)).ReturnsAsync(groups);

    Assert.True(await Create().KeepIfAllowed(Link(allowed), cached: true));
    Assert.True(await Create().KeepIfAllowed(Link(allowed)));

    auth.Verify(a => a.GetGroups("client", true), Times.Once);
    auth.Verify(a => a.GetGroups("client", false), Times.Once);
  }

  [Fact]
  public async Task KeepIfAllowed_RechecksUncachedBeforeRevoking()
  {
    List<Guid> outdatedGroups = [Guid.NewGuid()];
    auth.Setup(a => a.GetGroups("client", true)).ReturnsAsync(outdatedGroups);
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), outdatedGroups)).Returns([]);
    var outdated = Link(allowed);
    var client = Link(forbidden);

    Assert.True(await Create().KeepIfAllowed(outdated, cached: true));
    Assert.Null(revoked);
    Assert.False(await Create().KeepIfAllowed(client, cached: true));
    Assert.Equal([client.Id], revoked);
    auth.Verify(a => a.GetGroups("client", true), Times.Exactly(2));
    auth.Verify(a => a.GetGroups("client", false), Times.Exactly(2));
  }
}
