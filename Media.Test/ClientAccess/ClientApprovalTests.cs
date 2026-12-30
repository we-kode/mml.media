using Media.API.Authorization;
using Media.API.Controllers.ClientAccess;
using Media.API.Controllers.Messaging;
using Media.API.Controllers.Recordings;
using Media.API.Controllers.Sharing;
using Media.API.Services.ClientAccess;
using Media.Application.Models.ClientAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

public class ClientApprovalTests
{
  private (HttpStatusCode Status, string Body) access;
  private (HttpStatusCode Status, string Body) groups = (HttpStatusCode.NotFound, string.Empty);

  private AuthorizationClient Client()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ApiClient:ClientId"] = "a", ["ApiClient:ClientSecret"] = "b" }).Build();
    var handler = new IdentityHandler(path => path.EndsWith("/groups", StringComparison.Ordinal) ? groups : access);
    return new AuthorizationClient(new HttpClient(handler) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions()), configuration, NullLogger<AuthorizationClient>.Instance);
  }

  private static string Json(bool approved, params Guid[] ids) =>
    $"{{\"isApproved\":{(approved ? "true" : "false")},\"isConfirmed\":true,\"groups\":[{string.Join(',', Array.ConvertAll(ids, id => $"\"{id}\""))}]}}";

  [Fact]
  public async Task WaitingClient_GetsItsGroupsAtOnceAfterTheApproval()
  {
    var client = Client();
    var group = Guid.NewGuid();
    access = (HttpStatusCode.OK, Json(false));
    Assert.Empty((await client.GetGroups("new"))!);
    Assert.False((await client.GetAccess("new"))!.IsApproved);

    access = (HttpStatusCode.OK, Json(true, group));
    Assert.Equal([group], await client.GetGroups("new"));

    // the state of an approved client is cached
    access = (HttpStatusCode.InternalServerError, string.Empty);
    Assert.True((await client.GetAccess("new"))!.IsApproved);
  }

  [Fact]
  public async Task OlderIdentity_ApprovesEveryClient()
  {
    var group = Guid.NewGuid();
    access = (HttpStatusCode.NotFound, string.Empty);
    groups = (HttpStatusCode.OK, $"[\"{group}\"]");

    var state = (await Client().GetAccess("client"))!;

    Assert.True(state.IsApproved && state.IsConfirmed);
    Assert.Equal([group], state.Groups);
  }

  [Fact]
  public async Task DeletedClientAndFailure_AreNotApproved()
  {
    access = (HttpStatusCode.NotFound, "CLIENT_NOT_FOUND");
    Assert.False((await Client().GetAccess("client"))!.IsApproved);

    access = (HttpStatusCode.InternalServerError, string.Empty);
    Assert.Null(await Client().GetAccess("client"));
  }

  [Theory]
  [InlineData(true, false, null)]
  [InlineData(false, false, StatusCodes.Status403Forbidden)]
  [InlineData(null, false, StatusCodes.Status503ServiceUnavailable)]
  [InlineData(false, true, null)]
  public async Task RequireApproval_RefusesOnlyWaitingClients(bool? approved, bool admin, int? status)
  {
    var authClient = new Mock<IAuthorizationClient>();
    authClient.Setup(a => a.GetAccess("client", true)).ReturnsAsync(approved is { } value ? new ClientAccessState(value, true, []) : null);
    var http = new DefaultHttpContext
    {
      User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "client"), new Claim("role", admin ? "Admin" : "Client")], "test")),
      RequestServices = new ServiceCollection().AddSingleton(authClient.Object).BuildServiceProvider(),
    };
    var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
    var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object());
    var called = false;

    await new RequireApprovalAttribute().OnActionExecutionAsync(context, () =>
    {
      called = true;
      return Task.FromResult(new ActionExecutedContext(action, [], new object()));
    });

    Assert.Equal(status == null, called);
    Assert.Equal(status, context.Result switch { ForbidResult => StatusCodes.Status403Forbidden, StatusCodeResult result => result.StatusCode, _ => null });
  }

  [Theory]
  [InlineData(typeof(FavoriteController), null)]
  [InlineData(typeof(ClientSettingsController), null)]
  [InlineData(typeof(ClientDataController), null)]
  [InlineData(typeof(ShareQueryController), null)]
  [InlineData(typeof(NotificationController), nameof(NotificationController.Active))]
  [InlineData(typeof(RecordController), nameof(RecordController.GetCover))]
  public void DataWithoutGroups_RequiresTheApproval(Type controller, string? action)
  {
    MemberInfo member = action == null ? controller : controller.GetMethod(action)!;
    Assert.NotNull(member.GetCustomAttribute<RequireApprovalAttribute>());
  }
}
