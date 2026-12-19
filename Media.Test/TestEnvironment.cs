using Media.API.Authorization;
using Media.API.Services;
using Moq;
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Media.Test;

internal static class TestEnvironment
{
  public const string Instance = "alpha";

  [ModuleInitializer]
  internal static void Initialize()
  {
    Environment.SetEnvironmentVariable("INSTANCE", Instance);
  }

  /// <summary>
  /// Subject of admins in tests. Admin permissions are loaded by the numeric user id.
  /// </summary>
  public const string AdminSubject = "1";

  public static Mock<IAuthorizationClient> GrantAll(this Mock<IAuthorizationClient> authClient)
  {
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>())).ReturnsAsync(new AdminPermissions([Application.Constants.Permissions.FullAccess], true));
    return authClient;
  }

  public static string CreateTempFolder()
  {
    var path = Path.Combine(Path.GetTempPath(), "mml-media-test", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    return path;
  }
}
