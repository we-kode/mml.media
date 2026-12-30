using Media.API.Contracts.Sharing;
using Media.API.Controllers.Sharing;
using Media.API.Services.ClientAccess;
using Media.API.Services.Sharing;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.Recordings;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Sharing;

public class ShareControllerTests
{
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<IShareRuleRepository> rules = new();
  private readonly Mock<IShareLinkRepository> links = new();
  private readonly Mock<ISettingRepository> settings = new();
  private readonly Mock<IAuthorizationClient> auth = new Mock<IAuthorizationClient>().GrantAll();
  private readonly ShareOptions options = new() { MaxRecordsPerLink = 5 };
  private readonly List<Guid> groups = [Guid.NewGuid()];
  private DateTime createdExpires;
  private bool createdSingleUse;
  private bool createdAllowListening;
  private string? createdHash;

  public ShareControllerTests()
  {
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns((string _, string d) => d);
    auth.Setup(a => a.GetGroups("client", true)).ReturnsAsync(groups);
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>())).Returns((IEnumerable<Guid> ids, IList<Guid> _) => [.. ids]);
    links.Setup(l => l.Create(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>()))
      .Callback((string hash, DateTime expires, bool single, bool listening, string _, bool _, IList<Guid> _) =>
      {
        createdHash = hash;
        createdExpires = expires;
        createdSingleUse = single;
        createdAllowListening = listening;
      })
      .Returns(Task.CompletedTask);
  }

  private ShareController Create(bool admin)
  {
    var claims = new List<Claim> { new("sub", admin ? TestEnvironment.AdminSubject : "client") };
    if (admin)
    {
      claims.Add(new Claim("role", "Admin"));
    }

    return new ShareController(new ShareService(records.Object, rules.Object, links.Object, settings.Object, Options.Create(options)), rules.Object, links.Object, settings.Object, auth.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  [Fact]
  public async Task Check_ClientCountsOnlyRecordsAllowedByRules()
  {
    var allowed = Guid.NewGuid();
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.Is<IList<Guid>>(g => g.SequenceEqual(groups)))).Returns([allowed]);

    var result = await Create(false).Check(new ShareRequest { Records = [allowed, Guid.NewGuid()] });

    Assert.Equal(1, result.Value!.Shareable);
    Assert.Equal(2, result.Value.Total);
    Assert.Equal([allowed], result.Value.ShareableRecords);
    Assert.Equal(options.MaxRecordsPerLink, result.Value.Limit);
  }

  [Fact]
  public async Task Check_AdminMayShareAllExistingRecords()
  {
    var id = Guid.NewGuid();
    records.Setup(r => r.GetExistingIds(It.IsAny<IEnumerable<Guid>>())).Returns([id]);

    var result = await Create(true).Check(new ShareRequest { Records = [id, Guid.NewGuid()] });

    Assert.Equal(1, result.Value!.Shareable);
    Assert.Equal(2, result.Value.Total);
    Assert.Equal([id], result.Value.ShareableRecords);
    rules.Verify(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>()), Times.Never);
  }

  [Fact]
  public async Task Check_EmptyRequestIsRejected()
  {
    var result = await Create(false).Check(new ShareRequest());

    Assert.IsType<BadRequestResult>(result.Result);
  }
  [Fact]
  public async Task Create_ClientWithoutRuleIsForbiddenAndNoLinkIsCreated()
  {
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>())).Returns([]);

    var result = await Create(false).Create(new ShareRequest { Records = [Guid.NewGuid()] });

    Assert.IsType<ForbidResult>(result.Result);
    Assert.Null(createdHash);
  }

  [Fact]
  public async Task Create_SharesOnlyAllowedRecordsAndReportsSkipped()
  {
    var allowed = Guid.NewGuid();
    rules.Setup(r => r.FilterShareable(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>())).Returns([allowed]);

    var result = await Create(false).Create(new ShareRequest { Records = [allowed, Guid.NewGuid(), Guid.NewGuid()] });

    var response = result.Value!;
    Assert.Equal(1, response.Shared);
    Assert.Equal(2, response.Skipped);
    Assert.Equal(ShareTokens.Hash(response.Token), createdHash);
  }

  [Fact]
  public async Task Create_ClientCannotChooseValidityUnlessAllowed()
  {
    await Create(false).Create(new ShareRequest { Records = [Guid.NewGuid()], ValidForHours = 1, SingleUse = false });

    Assert.True(createdSingleUse);
    Assert.True(createdExpires > DateTime.UtcNow.AddDays(89));
  }

  [Fact]
  public async Task Create_ClientChoosesValidityIfAllowed()
  {
    settings.Setup(s => s.Get("Share.UserSettingsAllowed", It.IsAny<string>())).Returns("True");

    await Create(false).Create(new ShareRequest { Records = [Guid.NewGuid()], ValidForHours = 1, SingleUse = false });

    Assert.False(createdSingleUse);
    Assert.True(createdExpires < DateTime.UtcNow.AddHours(2));
  }

  [Theory]
  [InlineData(true, null, false)]
  [InlineData(true, false, false)]
  [InlineData(true, true, true)]
  [InlineData(false, null, false)]
  [InlineData(false, true, true)]
  public async Task Create_AllowsListeningOnlyIfRequestedWhenTheRequesterDecides(bool admin, bool? allowListening, bool expected)
  {
    settings.Setup(s => s.Get("Share.UserSettingsAllowed", It.IsAny<string>())).Returns("True");
    records.Setup(r => r.GetExistingIds(It.IsAny<IEnumerable<Guid>>())).Returns((IEnumerable<Guid> ids) => [.. ids]);

    await Create(admin).Create(new ShareRequest { Records = [Guid.NewGuid()], AllowListening = allowListening });

    Assert.Equal(expected, createdAllowListening);
  }

  [Theory]
  [InlineData("", true, true)]
  [InlineData("", false, true)]
  [InlineData("False", true, false)]
  [InlineData("True", null, true)]
  public async Task Create_ClientGetsListeningOfTheSettingsUnlessAllowedToChoose(string userAllowListening, bool? allowListening, bool expected)
  {
    settings.Setup(s => s.Get("Share.UserAllowListening", It.IsAny<string>())).Returns(userAllowListening);

    await Create(false).Create(new ShareRequest { Records = [Guid.NewGuid()], AllowListening = allowListening });

    Assert.Equal(expected, createdAllowListening);
  }

  [Fact]
  public void Settings_AreSavedAndLoadedWithListening()
  {
    var stored = new Dictionary<string, string>();
    settings.Setup(s => s.Save(It.IsAny<string>(), It.IsAny<string>())).Callback((string key, string value) => stored[key] = value);
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns((string key, string d) => stored.GetValueOrDefault(key, d));
    var controller = Create(true);

    Assert.True(controller.GetSettings().UserAllowListening);
    controller.SaveSettings(new ShareSettingsRequest { UserAllowListening = false });
    Assert.False(controller.GetSettings().UserAllowListening);
    controller.SaveSettings(new ShareSettingsRequest { UserAllowListening = true });
    Assert.True(controller.GetSettings().UserAllowListening);
    Assert.Equal("True", stored["Share.UserAllowListening"]);
  }

  [Fact]
  public void ShareSettingsRequest_WithoutUserAllowListeningAllowsListening()
  {
    var request = System.Text.Json.JsonSerializer.Deserialize<ShareSettingsRequest>("{\"userSettingsAllowed\":true,\"userSingleUse\":false}", System.Text.Json.JsonSerializerOptions.Web)!;

    Assert.True(request.UserAllowListening);
    Assert.False(System.Text.Json.JsonSerializer.Deserialize<ShareSettingsRequest>("{\"userAllowListening\":false}", System.Text.Json.JsonSerializerOptions.Web)!.UserAllowListening);
    Assert.Contains("\"userAllowListening\":true", System.Text.Json.JsonSerializer.Serialize(new ShareSettings(), System.Text.Json.JsonSerializerOptions.Web));
  }

  [Fact]
  public void ShareRequest_WithoutAllowListeningDeserializesToNull()
  {
    var request = System.Text.Json.JsonSerializer.Deserialize<ShareRequest>("{\"records\":[]}", System.Text.Json.JsonSerializerOptions.Web)!;

    Assert.Null(request.AllowListening);
    Assert.True(System.Text.Json.JsonSerializer.Deserialize<ShareRequest>("{\"allowListening\":true}", System.Text.Json.JsonSerializerOptions.Web)!.AllowListening);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(ShareSettings.MaxValidForHours + 1)]
  public async Task Create_AdminValidityOutOfRangeIsRejected(int hours)
  {
    records.Setup(r => r.GetExistingIds(It.IsAny<IEnumerable<Guid>>())).Returns((IEnumerable<Guid> ids) => [.. ids]);

    var result = await Create(true).Create(new ShareRequest { Records = [Guid.NewGuid()], ValidForHours = hours });

    Assert.IsType<BadRequestResult>(result.Result);
    Assert.Null(createdHash);
  }

  [Fact]
  public async Task Create_MoreRecordsThanConfiguredPerLinkAreRejected()
  {
    var ids = Enumerable.Range(0, options.MaxRecordsPerLink + 1).Select(_ => Guid.NewGuid()).ToList();

    var check = await Create(false).Check(new ShareRequest { Records = ids });
    var result = await Create(false).Create(new ShareRequest { Records = ids });
    var allowed = await Create(false).Create(new ShareRequest { Records = ids[..options.MaxRecordsPerLink] });

    Assert.Equal(options.MaxRecordsPerLink, check.Value!.Limit);
    Assert.IsType<BadRequestResult>(result.Result);
    Assert.Equal(options.MaxRecordsPerLink, allowed.Value!.Shared);
  }

  [Fact]
  public async Task Capability_FollowsRulesOfClientGroups()
  {
    rules.Setup(r => r.HasRules(It.Is<IList<Guid>>(g => g.SequenceEqual(groups)))).Returns(true);

    Assert.True(await Create(false).Capability());
    Assert.True(await Create(true).Capability());
  }

  [Fact]
  public async Task GetLinks_ReturnsOnlyLinksOfTheRequester()
  {
    var info = new ShareLinkInfo(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddDays(1), true, 3, true);
    links.Setup(l => l.GetActive(TestEnvironment.AdminSubject, It.IsAny<DateTime>())).Returns([info]);

    Assert.Equal([info], (IList<ShareLinkInfo>)Assert.IsType<OkObjectResult>((await Create(true).GetLinks()).Result).Value!);
  }

  [Fact]
  public async Task DeleteLink_DeletesLinkOfTheRequesterOnly()
  {
    var id = Guid.NewGuid();
    links.Setup(l => l.Delete(id, "client")).ReturnsAsync(true);

    Assert.IsType<OkResult>(await Create(false).DeleteLink(id));
    Assert.IsType<NotFoundResult>(await Create(false).DeleteLink(Guid.NewGuid()));
  }
}
