using Media.API.Authorization;
using Media.API.Contracts.Library;
using Media.API.Controllers.Library;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Library;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Library;

public class LibraryControllerTests
{
  private readonly Mock<ILibraryRepository> repository = new();
  private readonly Mock<ILibraryService> service = new();
  private readonly Mock<IAuthorizationClient> authClient = new();

  private LibraryController Create(params string[] permissions)
  {
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions(permissions, false));
    return new LibraryController(repository.Object, service.Object, authClient.Object)
    {
      ControllerContext = new ControllerContext
      {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", Roles.Admin)], "test")) },
      },
    };
  }

  [Theory]
  [InlineData(LibraryType.Genres, "genres")]
  [InlineData(LibraryType.Artists, "artists")]
  [InlineData(LibraryType.Albums, "albums")]
  public async Task Endpoints_RequireThePermissionOfTheType(LibraryType type, string area)
  {
    service.Setup(s => s.Rename(type, It.IsAny<Guid>(), "Name")).ReturnsAsync(LibraryResult<LibraryEntry>.Saved);
    service.Setup(s => s.Create(type, "Name")).ReturnsAsync(LibraryResult<LibraryEntry>.Saved);
    service.Setup(s => s.Merge(type, It.IsAny<Guid>(), It.IsAny<Guid>())).ReturnsAsync(LibraryResult<LibraryEntry>.Saved);
    service.Setup(s => s.Delete(type, It.IsAny<IReadOnlyCollection<Guid>>())).ReturnsAsync(LibraryResult<LibraryEntry>.Saved);
    repository.Setup(r => r.List(type, null, false, It.IsAny<int>(), It.IsAny<int>())).Returns(new LibraryEntries());
    repository.Setup(r => r.Get(type, It.IsAny<IEnumerable<Guid>>())).Returns([new LibraryEntry()]);
    var name = new LibraryChangeRequest { Name = "Name" };
    var allowed = Create($"{area}.view", $"{area}.create", $"{area}.edit", $"{area}.delete");
    Assert.NotNull((await allowed.List(type, null)).Value);
    Assert.NotNull((await allowed.Get(type, Guid.NewGuid())).Value);
    Assert.IsType<OkResult>(await allowed.Create(type, name));
    Assert.IsType<OkResult>(await allowed.Rename(type, Guid.NewGuid(), name));
    Assert.IsType<OkResult>(await allowed.Merge(type, Guid.NewGuid(), Guid.NewGuid()));
    Assert.IsType<OkResult>(await allowed.DeleteList(type, []));

    var others = new List<string>();
    foreach (var other in new[] { "genres", "artists", "albums" })
    {
      if (other != area)
      {
        others.AddRange([$"{other}.view", $"{other}.create", $"{other}.edit", $"{other}.delete"]);
      }
    }

    var denied = Create([.. others]);
    Assert.IsType<ForbidResult>((await denied.List(type, null)).Result);
    Assert.IsType<ForbidResult>((await denied.Get(type, Guid.NewGuid())).Result);
    Assert.IsType<ForbidResult>(await denied.Create(type, name));
    Assert.IsType<ForbidResult>(await denied.Rename(type, Guid.NewGuid(), name));
    Assert.IsType<ForbidResult>(await denied.Merge(type, Guid.NewGuid(), Guid.NewGuid()));
    Assert.IsType<ForbidResult>(await denied.DeleteList(type, []));
  }

  [Fact]
  public async Task Conflict_ReturnsTheExistingEntry()
  {
    var existing = new LibraryEntry { Name = "Name" };
    service.Setup(s => s.Rename(LibraryType.Genres, It.IsAny<Guid>(), "Name")).ReturnsAsync(LibraryResult<LibraryEntry>.Conflict(existing));

    var result = await Create(Permissions.Genres.Edit).Rename(LibraryType.Genres, Guid.NewGuid(), new LibraryChangeRequest { Name = "Name" });

    Assert.Equal([existing], Assert.IsType<IList<LibraryEntry>>(Assert.IsType<ConflictObjectResult>(result).Value, exactMatch: false));
  }

  [Theory]
  [InlineData(new byte[0], false)]
  [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38 }, false)]
  [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, true)]
  public async Task Cover_RequiresSupportedImage(byte[] data, bool accepted)
  {
    var covers = new Mock<ICoverService>();
    covers.Setup(c => c.Create(data, It.IsAny<CoverChange>())).ReturnsAsync(LibraryResult<Cover>.Saved);
    var controller = new CoverController(Mock.Of<ICoverRepository>(), covers.Object, new ConfigurationBuilder().Build());

    var result = await controller.Create(new CoverRequest { Data = data });

    Assert.Equal(accepted ? typeof(OkResult) : typeof(BadRequestResult), result.GetType());
  }
}
