using Media.API.Controllers.ClientAccess;
using Media.API.Services.ClientAccess;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

public class GroupControllerTests
{
  private readonly Mock<IGroupRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new Mock<IAuthorizationClient>().GrantAll();

  private GroupController Create(string? role = null)
  {
    var claims = new List<Claim> { new("sub", "client") };
    if (role != null)
    {
      claims.Add(new Claim(OpenIddict.Abstractions.OpenIddictConstants.Claims.Role, role));
    }

    return new GroupController(repository.Object, authClient.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  [Fact]
  public async Task Mine_ReturnsTheGroupsOfTheClient()
  {
    var group = new Group(Guid.NewGuid(), "Choir", false);
    authClient.Setup(a => a.GetGroups("client", true)).ReturnsAsync([group.Id]);
    repository.Setup(r => r.Get(It.Is<IList<Guid>>(ids => ids.SequenceEqual(new[] { group.Id })))).Returns([group]);

    var groups = await Create().Mine();

    Assert.Equal([group], groups);
  }

  [Fact]
  public async Task Mine_ForAdmin_ReturnsNoGroups()
  {
    repository.Setup(r => r.Get(It.IsAny<IList<Guid>>())).Returns((IList<Guid> ids) => ids.Select(id => new Group(id, "", false)).ToList());

    var groups = await Create("Admin").Mine();

    Assert.Empty(groups);
    authClient.Verify(a => a.GetGroups(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }
}
