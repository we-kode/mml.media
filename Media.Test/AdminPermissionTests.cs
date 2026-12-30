using Media.API.Authorization;
using Media.API.Contracts;
using Media.API.Contracts.Messaging;
using Media.API.Contracts.Recordings;
using Media.API.Controllers;
using Media.API.Controllers.Messaging;
using Media.API.Controllers.Recordings;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Constants.Recordings;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Repositories.Messaging;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Media.Application.Models.Messaging;
using Media.Application.Models.Recordings;
using Media.Infrastructure.Services.Recordings;
using Messages.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Record = Media.Application.Models.Recordings.Record;

namespace Media.Test;

public class AdminPermissionTests
{
  private readonly Guid group = Guid.NewGuid();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<IRecordService> recordService = new();
  private readonly Mock<IAuthorizationClient> authClient = new();

  public AdminPermissionTests()
  {
    records.Setup(r => r.Exists(It.IsAny<Guid>())).Returns(true);
    records.Setup(r => r.GetRecord(It.IsAny<Guid>())).Returns(() => new Record(Guid.Empty, "Title", 1, "Artist", DateTime.UtcNow, TimeSpan.Zero, 0, [new Group(group, "Group", false)]));
    records
      .Setup(r => r.List(It.IsAny<string?>(), It.IsAny<Media.Application.Contracts.Repositories.Recordings.TagFilter>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<int>(), It.IsAny<int>()))
      .Returns(() => new Records());
  }

  private void Grant(params string[] permissions)
    => authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions(permissions, false));

  private static HttpContext Context(bool admin) => new DefaultHttpContext
  {
    User = new ClaimsPrincipal(new ClaimsIdentity(
      admin ? [new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", Roles.Admin)] : [new Claim("sub", "client"), new Claim("role", Roles.Client)],
      "test")),
  };

  private RecordController RecordController(bool admin = true) => new(
    records.Object,
    new RecordQueryService(records.Object, Mock.Of<ISemanticSearch>()),
    recordService.Object,
    Mock.Of<ICoverLoader>(),
    authClient.Object,
    new ConfigurationBuilder().Build(),
    Mock.Of<ITranscriptRepository>(),
    Mock.Of<ITranscriptService>(),
    new RecordChangeService(Mock.Of<ICoverRepository>(), Mock.Of<IRecordValidator>(v => v.Validate(It.IsAny<RecordTags>()) == new Dictionary<string, string>()), recordService.Object))
  {
    ControllerContext = new ControllerContext { HttpContext = Context(admin) },
  };

  private static RecordChangeRequest Change(string title, Guid groupId) => new(Guid.NewGuid(), title, "Artist", [new Group(groupId, "Group", false)]);

  [Fact]
  public async Task SharedEndpoint_AdminWithoutPermission_IsForbidden()
  {
    Grant(Permissions.Livestreams.View);
    Assert.IsType<ForbidResult>(await Refusal(admin: true));

    Grant(Permissions.Records.View);
    Assert.Null(await Refusal(admin: true));
  }

  [Fact]
  public async Task SharedEndpoint_Client_IsNotAffected()
  {
    authClient.Setup(a => a.GetGroups("client", It.IsAny<bool>())).ReturnsAsync([group]);

    Assert.Null(await Refusal(admin: false));
    Assert.NotNull((await RecordController(admin: false).List(new API.Contracts.Recordings.TagFilter(), null)).Value);
    authClient.Verify(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>()), Times.Never);
  }

  [Fact]
  public async Task SharedEndpoint_PermissionsCannotBeLoaded_IsForbidden()
  {
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync((AdminPermissions?)null);

    Assert.IsType<ForbidResult>(await Refusal(admin: true));
  }

  [Fact]
  public void SharedEndpoints_RequireThePermissionsOfAdmins()
  {
    var expected = new Dictionary<string, string>
    {
      ["LivestreamController.Get"] = Permissions.Livestreams.View,
      ["LivestreamController.List"] = Permissions.Livestreams.View,
      ["RecordController.Check"] = Permissions.Records.Upload,
      ["RecordController.Get"] = Permissions.Records.View,
      ["RecordController.GetTranscript"] = Permissions.Transcripts.View,
      ["RecordController.List"] = Permissions.Records.View,
      ["RecordController.ListFolder"] = Permissions.Records.View,
      ["RecordController.Similar"] = Permissions.Records.View,
      ["ShareController.Check"] = Permissions.Share.Create,
      ["ShareController.Create"] = Permissions.Share.Create,
      ["ShareController.DeleteLink"] = Permissions.Share.Create,
      ["ShareController.GetLinks"] = Permissions.Share.Create,
      ["StreamController.Get"] = Permissions.Records.View,
      ["StreamController.Next"] = Permissions.Records.View,
      ["StreamController.Peaks"] = Permissions.Records.View,
      ["StreamController.Play"] = Permissions.Records.View,
      ["StreamController.Previous"] = Permissions.Records.View,
      ["StreamController.Upcoming"] = Permissions.Records.View,
    };

    var actual = typeof(RecordController).Assembly.GetTypes()
      .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
      .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
      .Where(m => m.GetCustomAttribute<RequireAdminPermissionAttribute>() != null)
      .ToDictionary(m => $"{m.DeclaringType!.Name}.{m.Name}", m => m.GetCustomAttribute<RequireAdminPermissionAttribute>()!.AnyOf.Single());

    Assert.Equal(expected.OrderBy(e => e.Key), actual.OrderBy(e => e.Key));
  }

  // the answer of the filter of an endpoint, which clients and admins share, or null if the endpoint is executed
  private async Task<IActionResult?> Refusal(bool admin)
  {
    var context = Context(admin);
    context.RequestServices = new ServiceCollection().AddSingleton(authClient.Object).BuildServiceProvider();
    var filter = typeof(RecordController).GetMethod(nameof(API.Controllers.Recordings.RecordController.List))!.GetCustomAttribute<RequireAdminPermissionAttribute>()!;
    var executing = new ActionExecutingContext(new ActionContext(context, new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), new object());
    var executed = false;
    await filter.OnActionExecutionAsync(executing, () =>
    {
      executed = true;
      return Task.FromResult(new ActionExecutedContext(executing, [], new object()));
    });
    Assert.Equal(executed, executing.Result == null);
    return executing.Result;
  }

  [Fact]
  public async Task RecordChange_RequiresPermissionOfEveryChangedPart()
  {
    Grant(Permissions.Records.AssignGroups);
    Assert.IsType<OkResult>(await RecordController().Post(Change("Title", Guid.NewGuid())));
    Assert.IsType<ForbidResult>(await RecordController().Post(Change("New title", group)));

    Grant(Permissions.Records.Edit);
    Assert.IsType<OkResult>(await RecordController().Post(Change("New title", group)));
    Assert.IsType<ForbidResult>(await RecordController().Post(Change("New title", Guid.NewGuid())));
  }

  [Fact]
  public async Task Upload_OnlyDefaultGroupsWithoutPermissionToAssign()
  {
    var defaultGroup = Guid.NewGuid();
    var groups = new Mock<IGroupRepository>();
    groups.Setup(g => g.GetDefaultGroups()).Returns([defaultGroup]);
    async Task<IActionResult> Upload(Guid id)
    {
      var context = Context(true);
      context.Request.Form = new FormCollection(new() { ["Groups"] = id.ToString(), ["LastModifiedDate"] = "2024-01-01" }, new FormFileCollection { new FormFile(System.IO.Stream.Null, 0, 0, "file", "a.mp3") });
      return await new UploadController(Mock.Of<IUploadService>(u => u.Upload(It.IsAny<UploadFile>(), It.IsAny<List<Guid>>(), null, It.IsAny<CancellationToken>()) == Task.FromResult<string?>(RecordErrors.EmptyFile)), Mock.Of<IRecordValidator>(), groups.Object, authClient.Object, new ConfigurationBuilder().Build(), NullLogger<UploadController>.Instance)
      {
        ControllerContext = new ControllerContext { HttpContext = context },
      }.Post();
    }

    Grant(Permissions.Records.Upload);
    Assert.IsType<BadRequestObjectResult>(await Upload(defaultGroup));
    Assert.IsType<ForbidResult>(await Upload(group));

    Grant(Permissions.Records.Upload, Permissions.Records.AssignGroups);
    Assert.IsType<BadRequestObjectResult>(await Upload(group));
  }

  [Fact]
  public async Task Announcement_RequiresPermissionOfEveryChangedPart()
  {
    var id = Guid.NewGuid();
    var repository = new Mock<INotificationRepository>();
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.Load(id)).Returns(new Notification { NotificationId = id, Title = "Title", Message = "Text", Groups = [new Group(group, "Group", false)] });
    Task<IActionResult> Save(Guid? target, string title, params Guid[] groups) => new NotificationController(repository.Object, authClient.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = Context(true) },
    }.Post(new NotificationChangeRequest { NotificationId = target, Title = title, Message = "Text", Groups = [.. groups.Select(g => new Group(g, "Group", false))] });

    Grant(Permissions.Announcements.AssignGroups);
    Assert.IsType<OkResult>(await Save(id, "Title", Guid.NewGuid()));
    Assert.IsType<ForbidResult>(await Save(id, "New", group));
    Assert.IsType<ForbidResult>(await Save(null, "New"));

    Grant(Permissions.Announcements.Edit);
    Assert.IsType<OkResult>(await Save(id, "New", group));
    Assert.IsType<ForbidResult>(await Save(id, "New"));

    Grant(Permissions.Announcements.Create);
    Assert.IsType<OkResult>(await Save(null, "New"));
    Assert.IsType<ForbidResult>(await Save(null, "New", group));
  }

  [Theory]
  [InlineData(StorageWarning.SettingKey, Permissions.Settings.Storage, true)]
  [InlineData("UploadValidation", Permissions.Settings.Storage, false)]
  [InlineData("UploadValidation", Permissions.Settings.UploadValidation, true)]
  [InlineData("UnknownSetting", Permissions.Settings.UploadValidation, false)]
  public async Task Setting_RequiresPermissionOfItsKey(string key, string permission, bool allowed)
  {
    Grant(permission);
    var controller = new SettingsController(Mock.Of<ISettingRepository>(), authClient.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = Context(true) },
    };

    var result = await controller.Post(key, new ValueRequest { Value = "80" });

    if (allowed)
    {
      Assert.IsType<OkResult>(result);
    }
    else
    {
      Assert.IsType<ForbidResult>(result);
    }
  }

  [Fact]
  public async Task PermissionHandler_GrantsOnlyMatchingPermissions()
  {
    Grant(Permissions.Records.View);
    var context = Context(true);
    var handler = new PermissionHandler(authClient.Object);
    var granted = new AuthorizationHandlerContext([new PermissionRequirement([Permissions.Records.Delete, Permissions.Records.View])], context.User, context);
    var denied = new AuthorizationHandlerContext([new PermissionRequirement([Permissions.Records.Delete])], context.User, Context(true));

    await handler.HandleAsync(granted);
    await handler.HandleAsync(denied);

    Assert.True(granted.HasSucceeded);
    Assert.False(denied.HasSucceeded);
  }

  [Fact]
  public void FullAccess_GrantsEveryPermission()
  {
    Assert.True(new AdminPermissions([Permissions.FullAccess], true).HasAny("feature.addedLater"));
    Assert.False(AdminPermissions.None.HasAny(Permissions.Records.View));
  }

  [Fact]
  public async Task AuthorizationClient_CachesPermissionsUntilTheyChange()
  {
    var handler = new CountingHandler();
    var cache = new MemoryCache(new MemoryCacheOptions());
    var client = new AuthorizationClient(new HttpClient(handler) { BaseAddress = new Uri("http://identity/") }, cache, Configuration(), NullLogger<AuthorizationClient>.Instance);

    Assert.Equal([Permissions.Records.View], (await client.GetAdminPermissions(1))!.Permissions);
    await client.GetAdminPermissions(1);
    Assert.Equal(1, handler.PermissionRequests);

    await client.Handle(new AdminPermissionsChanged(1));
    await client.GetAdminPermissions(1);
    Assert.Equal(2, handler.PermissionRequests);

    await client.GetAdminPermissions(2);
    Assert.Equal(3, handler.PermissionRequests);
    await client.Handle(new AdminPermissionsChanged(null));
    await client.GetAdminPermissions(1);
    await client.GetAdminPermissions(2);
    Assert.Equal(5, handler.PermissionRequests);
  }

  [Fact]
  public async Task AuthorizationClient_ChecksEachSession()
  {
    var handler = new CountingHandler();
    var client = new AuthorizationClient(new HttpClient(handler) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions()), Configuration(), NullLogger<AuthorizationClient>.Instance);

    await client.GetAdminPermissions(1, "a");
    await client.GetAdminPermissions(1, "b");
    await client.GetAdminPermissions(1, "a");

    Assert.Equal(2, handler.PermissionRequests);
  }

  [Theory]
  [InlineData(HttpStatusCode.OK, "{}", true)]
  [InlineData(HttpStatusCode.NotFound, "ADMIN_NOT_FOUND", false)]
  [InlineData(HttpStatusCode.NotFound, "", null)]
  [InlineData(HttpStatusCode.InternalServerError, "", null)]
  public async Task AuthorizationClient_KnowsDeletedAdmins(HttpStatusCode status, string body, bool? exists)
  {
    var client = new AuthorizationClient(new HttpClient(new IdentityHandler(() => (status, body))) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions()), Configuration(), NullLogger<AuthorizationClient>.Instance);

    Assert.Equal(exists, await client.AdminExists(1));
  }

  [Fact]
  public async Task AuthorizationClient_WithdrawnGroups_ExpireWhileTheClientKeepsAsking()
  {
    var groups = $"{{\"isApproved\":true,\"isConfirmed\":true,\"groups\":[\"{Guid.NewGuid()}\"]}}";
    var clock = new CacheClock();
    var client = new AuthorizationClient(new HttpClient(new IdentityHandler(() => (HttpStatusCode.OK, groups))) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions { Clock = clock }), Configuration(), NullLogger<AuthorizationClient>.Instance);
    Assert.Single((await client.GetGroups("client"))!);

    groups = "{\"isApproved\":true,\"isConfirmed\":true,\"groups\":[]}";
    for (var minute = 0; minute < 5; minute++)
    {
      clock.UtcNow += TimeSpan.FromMinutes(1);
      await client.GetGroups("client");
    }

    Assert.Empty((await client.GetGroups("client"))!);
  }

  [Fact]
  public async Task AuthorizationClient_IdentityError_ReturnsNull()
  {
    var handler = new CountingHandler { PermissionStatus = HttpStatusCode.InternalServerError };
    var client = new AuthorizationClient(new HttpClient(handler) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions()), Configuration(), NullLogger<AuthorizationClient>.Instance);

    Assert.Null(await client.GetAdminPermissions(1));
  }

  [Fact]
  public async Task AuthorizationClient_InstancesShareTheAccessToken()
  {
    var handler = new CountingHandler();
    var cache = new MemoryCache(new MemoryCacheOptions());
    AuthorizationClient Create() => new(new HttpClient(handler, false) { BaseAddress = new Uri("http://identity/") }, cache, Configuration(), NullLogger<AuthorizationClient>.Instance);

    await Create().GetAdminPermissions(1);
    await Create().GetAdminPermissions(2);

    Assert.Equal(2, handler.PermissionRequests);
    Assert.Equal(1, handler.TokenRequests);
  }

  [Fact]
  public async Task AuthorizationClient_RejectedToken_IsRequestedAgain()
  {
    var handler = new CountingHandler();
    var client = new AuthorizationClient(new HttpClient(handler) { BaseAddress = new Uri("http://identity/") }, new MemoryCache(new MemoryCacheOptions()), Configuration(), NullLogger<AuthorizationClient>.Instance);
    await client.GetAdminPermissions(1);

    handler.RejectNext = true;

    Assert.NotNull(await client.GetAdminPermissions(2));
    Assert.Equal(2, handler.TokenRequests);
  }

  [Fact]
  public void EveryAdminEndpoint_RequiresPermission()
  {
    // Endpoints every admin may use, because they only read lookup data, global settings or the instance name.
    var anyAdmin = new HashSet<string>
    {
      "AiController.GetSettings", "FederationController.ListInstances", "GenreController.Bitrates", "GroupController.List", "LegacyRecordController.Bitrates",
      "SettingsController.Get", "SettingsController.Post", "StatisticsController.Status", "SyncController.GetInstance",
    };

    var missing = new List<string>();
    foreach (var type in typeof(RecordController).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) || typeof(Hub).IsAssignableFrom(t)))
    {
      var classAdmin = IsAdminOnly(type);
      if (typeof(Hub).IsAssignableFrom(type))
      {
        if (classAdmin && type.GetCustomAttribute<RequirePermissionAttribute>() == null)
        {
          missing.Add(type.Name);
        }

        continue;
      }

      foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
      {
        var name = $"{type.Name}.{method.Name}";
        var isGet = method.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any(a => a.HttpMethods.Contains("GET"));
        if ((classAdmin || IsAdminOnly(method))
          && method.GetCustomAttribute<RequirePermissionAttribute>() == null
          && !(anyAdmin.Contains(name) && (isGet || name == "SettingsController.Post")))
        {
          missing.Add(name);
        }
      }
    }

    Assert.Empty(missing);
  }

  private static bool IsAdminOnly(MemberInfo member)
    => member.GetCustomAttributes<AuthorizeAttribute>().Any(a => a.Policy == Roles.Admin && a is not RequirePermissionAttribute);

  private static IConfiguration Configuration() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?> { ["ApiClient:ClientId"] = "media", ["ApiClient:ClientSecret"] = "secret" })
    .Build();

  private class CountingHandler : HttpMessageHandler
  {
    public int PermissionRequests { get; private set; }

    public int TokenRequests { get; private set; }

    public bool RejectNext { get; set; }

    public HttpStatusCode PermissionStatus { get; init; } = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri!.AbsolutePath.EndsWith("/token"))
      {
        TokenRequests++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"t\",\"expires_in\":3600}") });
      }

      if (RejectNext)
      {
        RejectNext = false;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
      }

      PermissionRequests++;
      return Task.FromResult(new HttpResponseMessage(PermissionStatus)
      {
        Content = new StringContent($"{{\"permissions\":[\"{Permissions.Records.View}\"],\"isSuperadmin\":false}}", System.Text.Encoding.UTF8, "application/json"),
      });
    }
  }
}
