using Media.Application.Contracts.IO;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Options;
using Media.Application.Types;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

public class BackupFolder(BackupOptions options, string mountInfoPath = "/proc/self/mountinfo") : IBackupTarget
{
  // a network drive, which does not answer, blocks at most one thread
  private readonly SemaphoreSlim access = new(1);

  public async Task<BackupTargetStatus> Check(string? connectedDrive) =>
    (await RunStatus(() => (Describe(Read(connectedDrive).State), (string?)null)).ConfigureAwait(false)).Status;

  public Task<(BackupTargetStatus Status, string? Drive)> Connect(string? connectedDrive, bool replace) => RunStatus(() =>
  {
    var (state, drive) = Read(connectedDrive);
    if (state is not (BackupTargetState.NotConnected or BackupTargetState.Connected) && !(replace && state == BackupTargetState.OtherFolder))
    {
      return (Describe(state), (string?)null);
    }

    try
    {
      CheckWriting();
    }
    catch (IOException e)
    {
      return (new BackupTargetStatus(e.IsDiskFull() ? BackupTargetState.DiskFull : BackupTargetState.AccessDenied), (string?)null);
    }

    return (Describe(BackupTargetState.Connected), drive);
  });

  private (BackupTargetState State, string? Drive) Read(string? connectedDrive)
  {
    var drive = MountInfo.Identify(File.ReadLines(mountInfoPath), options.Path);
    if (drive == null || File.Exists(options.Path))
    {
      return (BackupTargetState.NotConfigured, null);
    }

    // fails, if the drive does not answer or may not be read
    _ = Directory.EnumerateFileSystemEntries(options.Path).Any();
    return (connectedDrive == null ? BackupTargetState.NotConnected : drive == connectedDrive ? BackupTargetState.Connected : BackupTargetState.OtherFolder, drive);
  }

  public BackupFile? Find(string connectedDrive, string path)
  {
    var file = new FileInfo(Resolve(connectedDrive, path));
    return file.Exists ? new BackupFile(file.Length, file.LastWriteTimeUtc) : null;
  }

  public Task<bool> Exists(string connectedDrive, string path) => Run(() => Path.Exists(Resolve(connectedDrive, path)));

  public Task<IList<BackupEntry>?> List(string connectedDrive, string path) => Run<IList<BackupEntry>?>(() =>
  {
    var folder = new DirectoryInfo(path.Length == 0 ? Root(connectedDrive) : Resolve(connectedDrive, path));
    return !folder.Exists
      ? null
      : [.. folder.EnumerateFileSystemInfos()
        .Where(entry => entry.LinkTarget == null && !entry.Name.StartsWith('.') && entry.Name.IsRelativePath())
        .Where(entry => entry is DirectoryInfo || entry.Extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        .Select(entry => entry is FileInfo file ? new BackupEntry(file.Name, false, file.Length) : new BackupEntry(entry.Name, true))
        .OrderByDescending(entry => entry.IsFolder)
        .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)];
  });

  public void Move(string connectedDrive, string path, string newPath)
  {
    var target = Resolve(connectedDrive, newPath);
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    File.Move(Resolve(connectedDrive, path), target, false);
  }

  public async Task Copy(string connectedDrive, string path, string targetPath, CancellationToken cancellationToken)
  {
    using var source = File.OpenRead(Resolve(connectedDrive, path));
    using var target = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write);
    await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
  }

  public async Task<BackupFile> Write(string connectedDrive, string path, Stream content, bool replace, CancellationToken cancellationToken)
  {
    var folder = Path.GetDirectoryName(Resolve(connectedDrive, path))!;
    Directory.CreateDirectory(folder);
    var temporaryPath = TemporaryPath(folder);
    try
    {
      using (var target = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
      {
        await content.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        target.Flush(true);
      }

      if (new FileInfo(temporaryPath).Length != content.Length)
      {
        throw new IOException("The file was not written completely.");
      }

      // the drive or a folder may be another one after a long transfer
      File.Move(temporaryPath, Resolve(connectedDrive, path), replace);
    }
    catch
    {
      File.Delete(temporaryPath);
      throw;
    }

    return Find(connectedDrive, path) ?? throw new IOException("The written file does not exist.");
  }

  private string Resolve(string connectedDrive, string path) => BackupPaths.Resolve(Root(connectedDrive), path);

  private string Root(string connectedDrive) =>
    Read(connectedDrive).State == BackupTargetState.Connected ? options.Path : throw new IOException("The connected drive is not available.");

  // a new file with an unknown name can not be a link, which leads out of the folder
  private static string TemporaryPath(string folder) => Path.Combine(folder, $".mml-{Guid.NewGuid():N}.part");

  private void CheckWriting()
  {
    var (path, temporaryPath) = (TemporaryPath(options.Path), TemporaryPath(options.Path));
    try
    {
      foreach (var name in new[] { path, temporaryPath })
      {
        using var file = new FileStream(name, FileMode.CreateNew, FileAccess.Write);
        file.WriteByte(0);
      }

      File.Move(temporaryPath, path, true);
    }
    finally
    {
      File.Delete(temporaryPath);
      File.Delete(path);
    }
  }

  private BackupTargetStatus Describe(BackupTargetState state)
  {
    if (state is BackupTargetState.NotConfigured or BackupTargetState.Unreachable)
    {
      return new BackupTargetStatus(state);
    }

    try
    {
      var drive = new DriveInfo(options.Path);
      return new BackupTargetStatus(state, drive.TotalSize, drive.AvailableFreeSpace);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
    {
      return new BackupTargetStatus(state);
    }
  }

  private async Task<(BackupTargetStatus Status, string? Drive)> RunStatus(Func<(BackupTargetStatus, string?)> action)
  {
    try
    {
      return await Run(action).ConfigureAwait(false);
    }
    catch (UnauthorizedAccessException)
    {
      return (new BackupTargetStatus(BackupTargetState.AccessDenied), null);
    }
    catch (IOException)
    {
      return (new BackupTargetStatus(BackupTargetState.Unreachable), null);
    }
  }

  private async Task<T> Run<T>(Func<T> action)
  {
    if (!await access.WaitAsync(options.Timeout).ConfigureAwait(false))
    {
      throw new IOException("The backup folder does not answer.");
    }

    var running = Task.Run(() =>
    {
      try
      {
        return action();
      }
      finally
      {
        access.Release();
      }
    });
    try
    {
      return await running.WaitAsync(options.Timeout).ConfigureAwait(false);
    }
    catch (TimeoutException e)
    {
      throw new IOException("The backup folder does not answer.", e);
    }
  }
}
