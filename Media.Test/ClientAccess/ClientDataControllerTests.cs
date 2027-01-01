using Media.API.Controllers.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Contracts.Repositories.Messaging;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Messaging;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Moq;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Claims;
using Xunit;
using StoredSettings = Media.Application.Models.ClientAccess.ClientSettings;

namespace Media.Test.ClientAccess;

public class ClientDataControllerTests
{
  private readonly Mock<IFavoriteRepository> favorites = new();
  private readonly Mock<IClientSettingsRepository> settings = new();
  private readonly Mock<IShareLinkRepository> shareLinks = new();
  private readonly Mock<INotificationRepository> notifications = new();

  private ClientDataController Create() => new(favorites.Object, settings.Object, shareLinks.Object, notifications.Object)
  {
    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "client")], "test")) } },
  };

  [Fact]
  public void Get_ReturnsOnlyTheDataOfTheRequestingClient()
  {
    favorites.Setup(f => f.Export("client")).Returns([("Mine", [new FavoriteEntry { Checksum = "c", Title = "Song" }])]);
    settings.Setup(s => s.Load("client")).Returns(new StoredSettings(null, 0));
    shareLinks.Setup(s => s.GetActive("client", It.IsAny<DateTime>())).Returns([new ShareLinkInfo(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddDays(1), true, 2, false)]);
    notifications.Setup(n => n.AddressedTo("client")).Returns([new Notification { Title = "Hello" }]);

    var data = Create().Get();

    var list = Assert.Single(data.Favorites);
    Assert.Equal("Mine", list.Name);
    Assert.Equal("Song", Assert.Single(list.Entries).Title);
    Assert.Null(data.Settings);
    Assert.Single(data.ShareLinks);
    Assert.Equal("Hello", Assert.Single(data.Notifications).Title);
  }

  [Fact]
  public void Get_IsLimitedToClients()
  {
    var type = typeof(ClientDataController);

    Assert.Equal(Roles.Client, type.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
    Assert.Equal(RateLimits.ClientData, type.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName);
    Assert.Equal((3, TimeSpan.FromMinutes(10)), RateLimits.Policies[RateLimits.ClientData]);
  }
}
