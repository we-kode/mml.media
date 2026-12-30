using Media.API.Authorization;
using Media.API.Controllers.Backup;
using Media.API.Services.Backup;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Backup;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Backup;

public sealed class BackupTests : IDisposable
{
  private const string Nas = "cifs //nas/backup";

  private readonly string path = TestEnvironment.CreateTempFolder();
  private readonly string mounts = Path.GetTempFileName();
  private readonly Mock<ISettingRepository> settings = new();
  private readonly BackupService service;
  private string storedDrive = string.Empty;

  public BackupTests()
  {
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns(() => storedDrive);
    settings.Setup(s => s.Save(It.IsAny<string>(), It.IsAny<string>())).Callback((string _, string value) => storedDrive = value);
    service = Create(path);
    Mount(path, Nas);
  }

  public void Dispose()
  {
    Directory.Delete(path, true);
    File.Delete(mounts);
  }

  private void Mount(string folder, string drive, string root = "/") => File.WriteAllLines(mounts,
  [
    "1 0 0:1 / / rw - overlay overlay rw",
    $"2 1 0:5 {root} {folder.Replace("\\", "\\134").Replace(" ", "\\040")} rw,relatime master:5 - {drive} rw,vers=3.1.1",
  ]);

  private BackupService Create(string folder, TimeSpan? timeout = null) =>
    new(new BackupFolder(new BackupOptions { Path = folder, Timeout = timeout ?? TimeSpan.FromSeconds(10) }, mounts), settings.Object);

  private async Task<BackupTargetState> State(BackupService? backup = null) => (await (backup ?? service).Status()).State;

  [Fact]
  public async Task Status_WithoutFolder_IsNotConfigured()
  {
    var file = Path.Combine(path, "null");
    await File.WriteAllTextAsync(file, string.Empty);
    Assert.Equal(BackupTargetState.NotConfigured, await State(Create(Path.Combine(path, "missing"))));

    Mount(file, "devtmpfs none", "/null");
    Assert.Equal(BackupTargetState.NotConfigured, await State(Create(file)));
    Assert.Equal(BackupTargetState.NotConfigured, (await Create(file).Connect(true)).State);
  }

  [Fact]
  public async Task Connect_LeavesNoFileBehind()
  {
    await File.WriteAllTextAsync(Path.Combine(path, "a.mp3"), "audio");
    Assert.Equal(BackupTargetState.NotConnected, await State());

    var status = await service.Connect(false);

    Assert.Equal(BackupTargetState.Connected, status.State);
    Assert.True(status.FreeBytes > 0);
    Assert.Equal(BackupTargetState.Connected, await State());
    Assert.Equal("cifs", storedDrive);
    Assert.Equal(["a.mp3"], Directory.GetFileSystemEntries(path).Select(Path.GetFileName));
    Assert.Equal("audio", await File.ReadAllTextAsync(Path.Combine(path, "a.mp3")));
  }

  [Fact]
  public async Task MissingMount_IsRecognizedUntilTheDriveIsBack()
  {
    await service.Connect(false);

    Mount(path, "ext4 /dev/sda1", "/mnt/nas");
    Assert.Equal(BackupTargetState.OtherFolder, await State());
    Assert.Equal(BackupTargetState.OtherFolder, (await service.Connect(false)).State);
    Assert.Equal("cifs", storedDrive);

    Mount(path, Nas);
    Assert.Equal(BackupTargetState.Connected, await State());

    Mount(path, "cifs //new-nas/records", "/mml");
    Assert.Equal(BackupTargetState.Connected, await State());

    Mount(path, "ext4 /dev/sda1", "/mnt/nas");
    Assert.Equal(BackupTargetState.Connected, (await service.Connect(true)).State);
    Assert.Equal(BackupTargetState.Connected, await State());
  }

  [Fact]
  public async Task Disconnect_StopsTheBackupUntilItIsConnectedAgain()
  {
    await service.Connect(false);
    Assert.NotNull(service.ConnectedDrive);

    service.Disconnect();
    Assert.Null(service.ConnectedDrive);
    Assert.Equal(BackupTargetState.NotConnected, await State());

    Mount(path, "nfs4 nas:/other");
    Assert.Equal(BackupTargetState.Connected, (await service.Connect(false)).State);
  }

  [Fact]
  public async Task Status_OfADisappearedDrive_IsUnreachable()
  {
    var folder = Path.Combine(path, "gone");
    Mount(folder, Nas);
    Assert.Equal(BackupTargetState.Unreachable, await State(Create(folder)));
  }

  [Theory]
  [InlineData("cifs //nas/backup", "/", "cifs")]
  [InlineData("cifs //192.168.1.5/my\\040share", "/mml", "cifs")]
  [InlineData("nfs4 nas:/volume1/backup", "/", "nfs4")]
  [InlineData("fuse.rclone cloud:mml", "/", "fuse.rclone")]
  [InlineData("ext4 /dev/sdb1", "/", "ext4 disk")]
  [InlineData("ext4 /dev/sda1", "/mnt/usb", "ext4")]
  public void Identify_RecognizesTheDrive(string drive, string root, string expected)
  {
    Mount("/backup", drive, root);
    Assert.Equal(expected, MountInfo.Identify(File.ReadLines(mounts), "/backup"));
    Assert.Null(MountInfo.Identify(File.ReadLines(mounts), "/other"));
  }

  [Fact]
  public void Identify_UsesTheLastMountOfAPath()
  {
    string[] lines = ["2 1 8:1 /mnt/nas /backup rw master:1 - ext4 /dev/sda1 rw", "3 2 0:9 / /backup rw master:2 - cifs //nas/backup rw", "damaged"];
    Assert.Equal("cifs", MountInfo.Identify(lines, "/backup"));
  }

  [Fact]
  public async Task Connect_WithoutWritingFiles_IsDenied()
  {
    Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.UserName != "root", "Folder rights need Linux and a user, who is not root.");
    var mode = File.GetUnixFileMode(path);
    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);

    var status = await service.Connect(false);
    File.SetUnixFileMode(path, mode);

    Assert.Equal(BackupTargetState.AccessDenied, status.State);
    Assert.Empty(storedDrive);
    Assert.Empty(Directory.GetFiles(path));
  }

  [Theory]
  [InlineData("240511/a.mp3", true)]
  [InlineData("../a.mp3", false)]
  [InlineData("240511/../../a.mp3", false)]
  [InlineData("/etc/passwd", false)]
  [InlineData("C:/Windows/a.mp3", false)]
  [InlineData("240511\\..\\a.mp3", false)]
  [InlineData("240511//a.mp3", false)]
  [InlineData("./a.mp3", false)]
  [InlineData("a\0.mp3", false)]
  [InlineData("", false)]
  public void Resolve_AcceptsOnlyPathsWithinTheFolder(string name, bool allowed)
  {
    if (allowed)
    {
      Assert.Equal(Path.GetFullPath(Path.Combine(path, name)), Path.GetFullPath(BackupPaths.Resolve(path, name)));
    }
    else
    {
      Assert.Throws<UnauthorizedAccessException>(() => BackupPaths.Resolve(path, name));
    }
  }

  [Fact]
  public async Task List_ShowsOnlyFoldersAndMp3Files()
  {
    var target = new BackupFolder(new BackupOptions { Path = path }, mounts);
    Directory.CreateDirectory(Path.Combine(path, "b", "sub"));
    foreach (var name in new[] { "z.MP3", "a.mp3", "notes.txt", ".mml-1.part", ".hidden.mp3", "b/c.mp3" })
    {
      await File.WriteAllTextAsync(Path.Combine(path, name), "12345", TestContext.Current.CancellationToken);
    }

    Assert.Equal([new("b", true), new("a.mp3", false, 5), new("z.MP3", false, 5)], (await target.List("cifs", string.Empty))!);
    Assert.Equal([new("sub", true), new("c.mp3", false, 5)], (await target.List("cifs", "b"))!);
    Assert.Null(await target.List("cifs", "missing"));
    Assert.True(await target.Exists("cifs", "b/c.mp3"));
    await Assert.ThrowsAsync<UnauthorizedAccessException>(() => target.List("cifs", ".."));
    await Assert.ThrowsAsync<IOException>(() => target.List("nfs4", string.Empty));
  }

  [Fact]
  public void Resolve_RejectsLinksOnEveryLevel()
  {
    Assert.SkipUnless(OperatingSystem.IsLinux(), "Links need additional rights on Windows.");
    Directory.CreateSymbolicLink(Path.Combine(path, "folder"), "/etc");
    File.CreateSymbolicLink(Path.Combine(path, "missing.mp3"), "/tmp/does-not-exist");
    Directory.CreateDirectory(Path.Combine(path, "a"));
    Directory.CreateSymbolicLink(Path.Combine(path, "a", "up"), "../..");

    Assert.All(["folder/passwd", "folder", "missing.mp3", "a/up/x.mp3"], name => Assert.Throws<UnauthorizedAccessException>(() => BackupPaths.Resolve(path, name)));
  }

  [Fact]
  public async Task Status_OfABlockedDrive_ReturnsAfterTheTimeout()
  {
    Assert.SkipUnless(OperatingSystem.IsLinux(), "Named pipes in folders need Linux.");
    File.Delete(mounts);
    using (var process = Process.Start("mkfifo", mounts))
    {
      await process.WaitForExitAsync(TestContext.Current.CancellationToken);
    }

    var backup = Create(path, TimeSpan.FromMilliseconds(200));
    var states = await Task.WhenAll(State(backup), State(backup)).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Assert.All(states, state => Assert.Equal(BackupTargetState.Unreachable, state));

    // the reader goes on, as soon as the pipe is written
    await File.WriteAllTextAsync(mounts, string.Empty, TestContext.Current.CancellationToken);
    File.Delete(mounts);
    Mount(path, Nas);
    await Task.Delay(100, TestContext.Current.CancellationToken);
    Assert.Equal(BackupTargetState.NotConnected, await State(backup));
  }

  [Fact]
  public async Task Status_ReturnsDetailsOnlyWithPermission()
  {
    await service.Connect(false);
    var authClient = new Mock<IAuthorizationClient>();
    var repository = Mock.Of<IBackupRepository>(b => b.Counts() == Task.FromResult(new BackupCounts(2, 1, DateTime.UtcNow.AddDays(-2))));
    var controller = new BackupController(service, repository, Mock.Of<IRecordBackupService>(), new BackupStatusService(service, repository), authClient.Object) { ControllerContext = new ControllerContext { HttpContext = TestEnvironment.AdminContext() } };

    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions([Permissions.Records.View], true));
    var limited = await controller.Status();
    controller.ControllerContext = new ControllerContext { HttpContext = TestEnvironment.AdminContext() };
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions([Permissions.Settings.Backup], true));
    var full = await controller.Status();

    Assert.Equal((BackupTargetState.Connected, true, false), (limited.State, limited.IsSetUp, limited.UsesSession));
    Assert.Null(limited.FreeBytes);
    Assert.Equal((2, 1, false), (limited.Waiting, limited.Problems, limited.IsDelayed));
    Assert.Null(limited.TotalBytes);
    Assert.True(full.TotalBytes >= full.FreeBytes);
  }
}
