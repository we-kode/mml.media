using Media.API.Contracts;
using System.Threading.Tasks;
using Media.API.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Media.API.Controllers;
using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Media.Test;

public class SettingsControllerTests
{
  private readonly Mock<ISettingRepository> repository = new();

  private SettingsController Create(Dictionary<string, string?> config)
  {
    return new SettingsController(repository.Object, new ConfigurationBuilder().AddInMemoryCollection(config).Build(), new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };
  }

  [Fact]
  public void GetStorage_ReturnsUsageOfAvailablePathsOnly()
  {
    repository.Setup(r => r.Get(StorageWarning.SettingKey, It.IsAny<string>())).Returns(string.Empty);
    var controller = Create(new()
    {
      { "Storage:Paths:Records", Path.GetTempPath() },
      { "Storage:Paths:Data", Path.Combine(Path.GetTempPath(), "mml-missing-storage-path") }
    });

    var result = controller.GetStorage();

    var storage = Assert.Single(result.Storages);
    Assert.Equal("Records", storage.Name);
    Assert.True(storage.TotalBytes > 0);
    Assert.Equal(storage.TotalBytes - storage.FreeBytes, storage.UsedBytes);
    Assert.InRange(storage.UsedPercent, 0, 100);
    Assert.Equal(StorageWarning.DefaultPercent, result.WarningThresholdPercent);
  }

  [Fact]
  public void GetStorage_ReturnsStoredThreshold()
  {
    repository.Setup(r => r.Get(StorageWarning.SettingKey, It.IsAny<string>())).Returns("75");

    Assert.Equal(75, Create([]).GetStorage().WarningThresholdPercent);
  }

  [Theory]
  [InlineData("49")]
  [InlineData("100")]
  [InlineData("abc")]
  public async Task Post_RejectsInvalidThreshold(string value)
  {
    Assert.IsType<BadRequestResult>(await Create([]).Post(StorageWarning.SettingKey, new ValueRequest { Value = value }));
    repository.Verify(r => r.Save(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Post_SavesValidThreshold()
  {
    Assert.IsType<OkResult>(await Create([]).Post(StorageWarning.SettingKey, new ValueRequest { Value = "80" }));
    repository.Verify(r => r.Save(StorageWarning.SettingKey, "80"), Times.Once);
  }

  [Fact]
  public async Task Post_RejectsAiSettings()
  {
    var result = await Create([]).Post(AiSettings.ChatKeyKey, new ValueRequest { Value = "key" });

    Assert.IsType<BadRequestResult>(result);
    repository.Verify(r => r.Save(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public void Get_ReturnsNoAiSettings()
  {
    repository.Setup(r => r.Get(AiSettings.ChatKeyKey, It.IsAny<string>())).Returns("protected");

    Assert.Equal(string.Empty, Create([]).Get(AiSettings.ChatKeyKey));
  }
}
