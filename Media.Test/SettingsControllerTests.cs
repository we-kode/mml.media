using Media.API.Contracts;
using Media.API.Controllers;
using Media.API.Services;
using Media.API.Services.ClientAccess;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Application.Models.Backup;
using Media.Application.Types.Backup;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test;

public class SettingsControllerTests
{
  private readonly Mock<ISettingRepository> repository = new();

  private SettingsController Create()
  {
    return new SettingsController(repository.Object, new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
    };
  }

  private Task<StorageResponse> GetStorage(Dictionary<string, string?> config, BackupTargetStatus backup) =>
    Create().GetStorage(new StorageService(repository.Object, Backup(backup), new ConfigurationBuilder().AddInMemoryCollection(config).Build()));

  [Fact]
  public async Task GetStorage_ReturnsUsageOfAvailablePathsOnly()
  {
    repository.Setup(r => r.Get(StorageWarning.SettingKey, It.IsAny<string>())).Returns(string.Empty);
    var result = await GetStorage(new()
    {
      { "Storage:Paths:Records", Path.GetTempPath() },
      { "Storage:Paths:Data", Path.Combine(Path.GetTempPath(), "mml-missing-storage-path") }
    }, new(BackupTargetState.NotConfigured));

    var storage = Assert.Single(result.Storages);
    Assert.Equal("Records", storage.Name);
    Assert.True(storage.TotalBytes > 0);
    Assert.Equal(storage.TotalBytes - storage.FreeBytes, storage.UsedBytes);
    Assert.InRange(storage.UsedPercent, 0, 100);
    Assert.Equal(StorageWarning.DefaultPercent, result.WarningThresholdPercent);
  }

  [Fact]
  public async Task GetStorage_ReturnsStoredThreshold()
  {
    repository.Setup(r => r.Get(StorageWarning.SettingKey, It.IsAny<string>())).Returns("75");

    Assert.Equal(75, (await GetStorage([], new(BackupTargetState.NotConfigured))).WarningThresholdPercent);
  }

  [Theory]
  [InlineData(BackupTargetState.Connected, true)]
  [InlineData(BackupTargetState.OtherFolder, false)]
  public async Task GetStorage_ReturnsUsageOfTheConnectedBackup(BackupTargetState state, bool expected)
  {
    var result = await GetStorage(new() { { "Storage:Paths:Records", Path.GetTempPath() } }, new(state, 200, 50));

    var backup = result.Storages.SingleOrDefault(s => s.Name == "Backup");
    Assert.Equal(expected, backup != null);
    Assert.Equal(expected ? 75 : null, backup?.UsedPercent);
  }

  private static IBackupService Backup(BackupTargetStatus status) => Mock.Of<IBackupService>(b => b.Status() == Task.FromResult(status));

  [Theory]
  [InlineData("49")]
  [InlineData("100")]
  [InlineData("abc")]
  public async Task Post_RejectsInvalidThreshold(string value)
  {
    Assert.IsType<BadRequestResult>(await Create().Post(StorageWarning.SettingKey, new ValueRequest { Value = value }));
    repository.Verify(r => r.Save(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Post_SavesValidThreshold()
  {
    Assert.IsType<OkResult>(await Create().Post(StorageWarning.SettingKey, new ValueRequest { Value = "80" }));
    repository.Verify(r => r.Save(StorageWarning.SettingKey, "80"), Times.Once);
  }

  [Fact]
  public async Task Post_RejectsAiSettings()
  {
    var result = await Create().Post(AiSettings.ChatKeyKey, new ValueRequest { Value = "key" });

    Assert.IsType<BadRequestResult>(result);
    repository.Verify(r => r.Save(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public void Get_ReturnsNoAiSettings()
  {
    repository.Setup(r => r.Get(AiSettings.ChatKeyKey, It.IsAny<string>())).Returns("protected");

    Assert.Equal(string.Empty, Create().Get(AiSettings.ChatKeyKey));
  }
}
