using Media.API.Controllers;
using Media.API.Services;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;
using Record = Media.Application.Models.Record;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test;

public class RecordControllerTests
{
  private readonly Guid group = Guid.NewGuid();
  private readonly Mock<IRecordRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new();

  public RecordControllerTests()
  {
    authClient.Setup(a => a.GetGroups("client")).ReturnsAsync([group]);
    repository.Setup(r => r.Exists(It.IsAny<Guid>())).Returns(true);
    repository.Setup(r => r.IsInGroup(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>())).Returns(true);
    repository.Setup(r => r.GetRecord(It.IsAny<Guid>())).Returns(NewRecord);
    repository.Setup(r => r.GetRecords(It.IsAny<List<string>>(), It.IsAny<IList<Guid>>())).Returns(() => [NewRecord()]);
    repository
      .Setup(r => r.List(It.IsAny<string?>(), It.IsAny<TagFilter>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<int>(), It.IsAny<int>()))
      .Returns(() => new Records { TotalCount = 1, Items = [NewRecord()] });
  }

  private Record NewRecord() => new(Guid.NewGuid(), "Title", 1, null, DateTime.UtcNow, TimeSpan.Zero, 0, [new Group(group, "Group", false)]);

  private RecordController Create(string? role = null)
  {
    var claims = new List<Claim> { new("sub", "client") };
    if (role != null)
    {
      claims.Add(new Claim(Claims.Role, role));
    }

    return new RecordController(
      repository.Object,
      Mock.Of<IArtistRepository>(),
      Mock.Of<IGenreRepository>(),
      Mock.Of<IAlbumRepository>(),
      Mock.Of<IRecordService>(),
      Mock.Of<ILanguageRepository>(),
      Mock.Of<ICoverLoader>(),
      authClient.Object,
      new ConfigurationBuilder().Build())
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private async Task<IEnumerable<Record>> Load(RecordController controller, string endpoint) => endpoint switch
  {
    "list" => (await controller.List(new API.Contracts.TagFilter(), null)).Items,
    "get" => [(await controller.Get(Guid.NewGuid())).Value!],
    _ => (await controller.Check(["checksum"])).Value!,
  };

  [Theory]
  [InlineData("list")]
  [InlineData("get")]
  [InlineData("check")]
  public async Task Records_ForClients_ContainNoGroups(string endpoint)
  {
    var record = Assert.Single(await Load(Create(), endpoint));

    Assert.Equal("Title", record.Title);
    Assert.Empty(record.Groups);
  }

  [Theory]
  [InlineData("list")]
  [InlineData("get")]
  [InlineData("check")]
  public async Task Records_ForAdmins_ContainTheGroups(string endpoint)
  {
    var record = Assert.Single(await Load(Create("Admin"), endpoint));

    Assert.Equal("Group", Assert.Single(record.Groups).Name);
  }
}
