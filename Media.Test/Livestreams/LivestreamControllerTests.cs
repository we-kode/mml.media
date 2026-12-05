using Media.API.Controllers;
using Media.API.Services;
using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Media.Application.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Livestreams;

public class LivestreamControllerTests
{
  private const string InternalUrl = "http://user:secret@10.0.0.5:8000/live";
  private readonly Guid id = Guid.NewGuid();
  private readonly Guid group = Guid.NewGuid();
  private readonly Mock<ILivestreamRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new();

  public LivestreamControllerTests()
  {
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.Load(id)).Returns(new LivestreamSettings
    {
      RecordId = id,
      Title = "Live",
      Url = InternalUrl,
      ProviderType = 1,
      Groups = [new Group(group, "Group", false)],
    });
    authClient.Setup(a => a.GetGroups("client")).ReturnsAsync([group]);
  }

  private LivestreamController Create(string? role = null)
  {
    var claims = new List<Claim> { new("sub", "client") };
    if (role != null)
    {
      claims.Add(new Claim(Claims.Role, role));
    }

    return new LivestreamController(repository.Object, authClient.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private static string Json(IActionResult result) => JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(result).Value);

  [Fact]
  public async Task Get_ForClientInGroup_ReturnsOnlyPublicFields()
  {
    repository.Setup(r => r.IsInGroup(id, It.Is<IList<Guid>>(g => g.Contains(group)))).Returns(true);

    var json = Json(await Create().Get(id));

    Assert.Contains("\"Title\":\"Live\"", json);
    Assert.Contains(id.ToString(), json);
    Assert.DoesNotContain("Url", json);
    Assert.DoesNotContain(InternalUrl, json);
    Assert.DoesNotContain("ProviderType", json);
    Assert.Contains("\"Groups\":[]", json);
  }

  [Fact]
  public async Task Get_ForClientOfOtherGroup_ReturnsForbidden()
  {
    repository.Setup(r => r.IsInGroup(id, It.IsAny<IList<Guid>>())).Returns(false);

    Assert.IsType<ForbidResult>(await Create().Get(id));
  }

  [Fact]
  public async Task Get_ForAdmin_ReturnsSettings()
  {
    var json = Json(await Create("Admin").Get(id));

    Assert.Contains(InternalUrl, json);
    Assert.Contains("Groups", json);
  }

  [Fact]
  public async Task Get_UnknownStream_ReturnsNotFound()
  {
    Assert.IsType<NotFoundResult>(await Create().Get(Guid.NewGuid()));
  }
}
