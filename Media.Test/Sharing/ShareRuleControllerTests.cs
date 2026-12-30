using Media.API.Contracts.Sharing;
using Media.API.Controllers.Sharing;
using Media.API.Services.ClientAccess;
using Media.API.Services.Sharing;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Sharing;

public class ShareRuleControllerTests
{
  private readonly Mock<IShareRuleRepository> repository = new();
  private readonly Mock<IShareLinkRevocationQueue> revocation = new();

  [Fact]
  public async Task Save_RejectsRuleWithoutCriterion()
  {
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    Assert.IsType<BadRequestResult>(await controller.Save(new ShareRuleRequest { Groups = [Guid.NewGuid()] }));
    repository.Verify(r => r.Save(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<IList<Guid>>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>()), Times.Never);
  }

  [Fact]
  public async Task Save_CreatesOrChangesRule()
  {
    var id = Guid.NewGuid();
    var group = Guid.NewGuid();
    var album = Guid.NewGuid();
    repository.Setup(r => r.Save(id, It.IsAny<string?>(), It.IsAny<IList<Guid>>(), false, It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>())).ReturnsAsync(true);
    repository.Setup(r => r.Save(null, It.IsAny<string?>(), It.IsAny<IList<Guid>>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>())).ReturnsAsync(true);
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    Assert.IsType<OkResult>(await controller.Save(new ShareRuleRequest { Groups = [group], Albums = [album] }));
    Assert.IsType<OkResult>(await controller.Save(new ShareRuleRequest { Id = id, Groups = [group], Albums = [album] }));
    repository.Verify(r => r.Save(null, It.IsAny<string?>(), new List<Guid> { group }, false, It.IsAny<IList<Guid>>(), new List<Guid> { album }, It.IsAny<IList<Guid>>()), Times.Once);
    revocation.Verify(r => r.Enqueue(), Times.Exactly(2));
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("Choir")]
  public async Task Save_PassesOptionalName(string? name)
  {
    var id = Guid.NewGuid();
    repository.Setup(r => r.Save(id, name, It.IsAny<IList<Guid>>(), true, It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>())).ReturnsAsync(true);
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    Assert.IsType<OkResult>(await controller.Save(new ShareRuleRequest { Id = id, Name = name, AllRecords = true }));
  }

  [Theory]
  [InlineData(1000, true)]
  [InlineData(1001, false)]
  public void Request_LimitsLengthOfName(int length, bool valid)
  {
    var request = new ShareRuleRequest { Name = new string('a', length) };

    Assert.Equal(valid, Validator.TryValidateObject(request, new ValidationContext(request), null, true));
  }

  [Fact]
  public async Task Save_AllowsRuleForAllRecordsWithoutCriterion()
  {
    var group = Guid.NewGuid();
    repository.Setup(r => r.Save(null, It.IsAny<string?>(), It.IsAny<IList<Guid>>(), true, It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>())).ReturnsAsync(true);
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    Assert.IsType<OkResult>(await controller.Save(new ShareRuleRequest { Groups = [group], AllRecords = true }));
    repository.Verify(r => r.Save(null, It.IsAny<string?>(), new List<Guid> { group }, true, It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>(), It.IsAny<IList<Guid>>()), Times.Once);
    revocation.Verify(r => r.Enqueue(), Times.Once);
  }

  [Fact]
  public async Task Save_ReportsUnknownRule()
  {
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    var result = await controller.Save(new ShareRuleRequest { Id = Guid.NewGuid(), Groups = [Guid.NewGuid()], Genres = [Guid.NewGuid()] });

    Assert.IsType<NotFoundResult>(result);
    revocation.Verify(r => r.Enqueue(), Times.Never);
  }

  [Fact]
  public void Get_ReportsUnknownRule()
  {
    var known = new ShareRule { Id = Guid.NewGuid() };
    repository.Setup(r => r.Load(known.Id)).Returns(known);
    var controller = new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };

    Assert.Same(known, controller.Get(known.Id).Value);
    Assert.IsType<NotFoundResult>(controller.Get(Guid.NewGuid()).Result);
  }

  [Fact]
  public async Task DeleteList_DeletesRules()
  {
    var ids = new List<Guid> { Guid.NewGuid() };

    Assert.IsType<OkResult>(await new ShareRuleController(repository.Object, revocation.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    }.DeleteList(ids));

    repository.Verify(r => r.Delete(ids), Times.Once);
    revocation.Verify(r => r.Enqueue(), Times.Once);
  }
}
