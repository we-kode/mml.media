using Media.API.Contracts.ClientAccess;
using Media.API.Controllers.ClientAccess;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Constants.ClientAccess;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using StoredSettings = Media.Application.Models.ClientAccess.ClientSettings;

namespace Media.Test.ClientAccess;

public class ClientSettingsControllerTests
{
  private readonly Mock<IClientSettingsRepository> repository = new();

  private ClientSettingsController Create()
  {
    var claims = new List<Claim> { new("sub", "client") };
    return new ClientSettingsController(repository.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private static ClientSettingsPayload Payload(params string[] categories) => new()
  {
    Version = 1,
    Categories = [.. categories],
    Values = categories.ToDictionary(c => c, _ => JsonSerializer.SerializeToElement(new { themeMode = "dark" })),
  };

  private static bool HasValidAnnotations(object model) => Validator.TryValidateObject(model, new ValidationContext(model), null, true);

  [Fact]
  public void Payload_IsReadFromTheJsonOfTheApp()
  {
    var payload = JsonSerializer.Deserialize<ClientSettingsPayload>(
      """{"version":1,"categories":["appearance"],"values":{"appearance":{"themeMode":"dark","unknown":[1]}}}""", JsonSerializerOptions.Web)!;

    Assert.Equal(1, payload.Version);
    Assert.Equal(["appearance"], payload.Categories);
    Assert.Equal("dark", payload.Values["appearance"].GetProperty("themeMode").GetString());
    Assert.Equal("""{"themeMode":"dark","unknown":[1]}""", payload.Values["appearance"].GetRawText());
  }

  [Theory]
  [InlineData("""{"version":1,"categories":[1],"values":{}}""")]
  [InlineData("""{"version":1,"categories":{},"values":{}}""")]
  [InlineData("""{"version":1,"categories":[],"values":[]}""")]
  public void Payload_WithWrongTypesIsRejected(string json)
  {
    Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ClientSettingsPayload>(json, JsonSerializerOptions.Web));
  }

  [Fact]
  public void Annotations_AcceptSettings()
  {
    Assert.True(HasValidAnnotations(Payload("appearance")));
    Assert.True(HasValidAnnotations(new ClientSettingsRequest { Payload = Payload() }));
  }

  public static TheoryData<ClientSettingsPayload> PayloadsWithInvalidAnnotations() =>
  [
    new ClientSettingsPayload { Version = 0, Categories = [], Values = [] },
    new ClientSettingsPayload { Version = 1, Values = [] },
    new ClientSettingsPayload { Version = 1, Categories = [] },
    new ClientSettingsPayload { Version = 1, Categories = [.. Enumerable.Repeat("c", ClientSettingsLimits.Categories + 1)], Values = [] },
  ];

  [Theory]
  [MemberData(nameof(PayloadsWithInvalidAnnotations))]
  public void Annotations_RejectInvalidSettings(ClientSettingsPayload payload)
  {
    Assert.False(HasValidAnnotations(payload));
  }

  [Fact]
  public void Annotations_RequireSettingsInTheRequest()
  {
    Assert.False(HasValidAnnotations(new ClientSettingsRequest()));
  }

  [Fact]
  public void IsValid_AcceptsSettings()
  {
    Assert.True(new ClientSettingsRequest { Payload = Payload("appearance", "list") }.IsValid());
  }

  [Theory]
  [InlineData(" ")]
  [InlineData("")]
  public void IsValid_RejectsEmptyCategoryNames(string category)
  {
    Assert.False(new ClientSettingsRequest { Payload = Payload(category) }.IsValid());
  }

  [Fact]
  public void IsValid_RejectsTooLongCategoryNames()
  {
    Assert.False(new ClientSettingsRequest { Payload = Payload(new string('c', ClientSettingsLimits.CategoryLength + 1)) }.IsValid());
  }

  [Fact]
  public void IsValid_RejectsTooLargeSettings()
  {
    var payload = Payload("appearance");
    payload.Values["appearance"] = JsonSerializer.SerializeToElement(new string('v', ClientSettingsLimits.Size));

    Assert.False(new ClientSettingsRequest { Payload = payload }.IsValid());
  }

  [Fact]
  public void Get_ReturnsSettingsOfTheClient()
  {
    var payload = Payload("appearance");
    repository.Setup(r => r.Load("client")).Returns(new StoredSettings(payload, 2));

    var result = Create().Get();

    Assert.Equal(2, result.TransferRevision);
    Assert.Same(payload, result.Payload);
  }

  [Fact]
  public void Get_ReturnsNoPayloadWithoutSettings()
  {
    repository.Setup(r => r.Load("client")).Returns(new StoredSettings(null, 0));

    Assert.Null(Create().Get().Payload);
  }

  [Fact]
  public async Task Save_StoresValidSettingsOfTheClient()
  {
    var payload = Payload("appearance");
    repository.Setup(r => r.Save("client", payload, 1)).ReturnsAsync(true);

    var result = await Create().Save(new ClientSettingsRequest { Payload = payload, TransferRevision = 1 });

    Assert.IsType<NoContentResult>(result);
  }

  [Fact]
  public async Task Save_ReportsConflictAfterTransfer()
  {
    var payload = Payload("appearance");
    repository.Setup(r => r.Save("client", payload, 0)).ReturnsAsync(false);

    var result = await Create().Save(new ClientSettingsRequest { Payload = payload });

    Assert.IsType<ConflictResult>(result);
  }

  [Fact]
  public async Task Save_RejectsInvalidSettings()
  {
    var result = await Create().Save(new ClientSettingsRequest { Payload = Payload(" ") });

    Assert.IsType<BadRequestResult>(result);
    repository.Verify(r => r.Save(It.IsAny<string>(), It.IsAny<ClientSettingsPayload>(), It.IsAny<long>()), Times.Never);
  }

  [Fact]
  public void Save_LimitsTheRequestSize()
  {
    var limit = typeof(ClientSettingsController).GetMethod(nameof(ClientSettingsController.Save))!.GetCustomAttribute<RequestSizeLimitAttribute>();

    Assert.NotNull(limit);
    Assert.Equal(64 * 1024, ClientSettingsLimits.RequestSize);
  }

  [Fact]
  public async Task Delete_RemovesSettingsOfTheClient()
  {
    Assert.IsType<NoContentResult>(await Create().Delete());
    repository.Verify(r => r.Delete("client"), Times.Once);
  }

  [Theory]
  [InlineData("", "target")]
  [InlineData("source", " ")]
  [InlineData("same", "same")]
  public async Task Transfer_InvalidClientsAreRejected(string source, string target)
  {
    var result = await Create().Transfer(new ClientTransferRequest { SourceClientId = source, TargetClientId = target }, Access(true));

    Assert.IsType<BadRequestResult>(result);
    repository.Verify(r => r.Transfer(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Transfer_CopiesSettings()
  {
    Assert.IsType<NoContentResult>(await Create().Transfer(new ClientTransferRequest { SourceClientId = "old", TargetClientId = "new" }, Access(true)));
    repository.Verify(r => r.Transfer("old", "new"), Times.Once);
  }

  [Theory]
  [InlineData(nameof(ClientSettingsController.Get), Roles.Client)]
  [InlineData(nameof(ClientSettingsController.Save), Roles.Client)]
  [InlineData(nameof(ClientSettingsController.Delete), Roles.Client)]
  [InlineData(nameof(ClientSettingsController.Transfer), Roles.Admin)]
  public void Actions_RequireTheirRole(string action, string role)
  {
    var policies = typeof(ClientSettingsController).GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).ToList();

    Assert.Equal([role], policies);
  }

  private static IAuthorizationClient Access(bool isConfirmed)
  {
    var client = new Mock<IAuthorizationClient>();
    client.Setup(a => a.GetAccess("new", false)).ReturnsAsync(new ClientAccessState(false, isConfirmed, []));
    return client.Object;
  }

  [Fact]
  public async Task Transfer_ToADeviceWithoutConfirmedCode_IsRefused()
  {
    Assert.IsType<ConflictResult>(await Create().Transfer(new ClientTransferRequest { SourceClientId = "old", TargetClientId = "new" }, Access(false)));

    repository.Verify(r => r.Transfer(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }
}
