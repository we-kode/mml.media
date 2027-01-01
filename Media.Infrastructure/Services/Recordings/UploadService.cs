using Media.Application.Constants.Recordings;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Recordings;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Recordings;

public class UploadService(
  IIndexService indexService,
  IAudioInspector audioInspector,
  IAudioConverter audioConverter,
  IRecordValidator recordValidator,
  IBackupService backupService,
  ILogger<UploadService> logger) : IUploadService
{
  public async Task<string?> Upload(UploadFile file, List<Guid> groups, UploadTags? tags, CancellationToken cancellationToken)
  {
    if (file.Content.Length == 0)
    {
      return RecordErrors.EmptyFile;
    }

    var fileName = Path.GetFileName(file.Name.Replace('\\', '/'));
    if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or "..")
    {
      return RecordErrors.InvalidFileName;
    }

    var isMp3 = audioInspector.IsMp3(file.Content);
    if (!isMp3 && !AudioFormats.IsSupported(fileName))
    {
      return RecordErrors.Format;
    }

    // uploads with the same file name at the same time do not replace each other
    var folder = Directory.CreateDirectory(Path.Combine(RecordPaths.Uploads, Guid.NewGuid().ToString("N")));
    var isAccepted = false;
    try
    {
      var path = Path.Combine(folder.FullName, fileName);
      await Store(file.Content, path, cancellationToken).ConfigureAwait(false);
      if (await Validate(path, isMp3, tags, cancellationToken).ConfigureAwait(false) is { } error)
      {
        return error;
      }

      isAccepted = true;
    }
    finally
    {
      if (!isAccepted)
      {
        folder.Delete(true);
      }
    }

    _ = Index(folder, fileName, file, groups, tags);
    return null;
  }

  private static async Task Store(Stream content, string path, CancellationToken cancellationToken)
  {
    content.Position = 0;
    using var stream = new FileStream(path, FileMode.Create);
    await content.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
  }

  private async Task<string?> Validate(string path, bool isMp3, UploadTags? tags, CancellationToken cancellationToken)
  {
    // validating the tags of an MP3 file fails already, if it is not readable
    AudioProbe? probe = null;
    if ((!isMp3 || tags != null) && (probe = await audioConverter.Probe(path, cancellationToken).ConfigureAwait(false)) == null)
    {
      return RecordErrors.Format;
    }

    return tags == null
      ? recordValidator.ValidateFile(path, probe)
      : recordValidator.ValidateUpload(tags.ToRecordTags()) ?? (indexService.IsIndexed(path) ? RecordErrors.Exists : null);
  }

  private async Task Index(DirectoryInfo folder, string fileName, UploadFile file, List<Guid> groups, UploadTags? tags)
  {
    try
    {
      var backup = backupService.ConnectedDrive == null ? null : file.Backup;
      await indexService.IndexFile(Path.Combine(folder.Name, fileName), file.ModifiedAt, groups, tags, backup).ConfigureAwait(false);
    }
    catch (Exception e)
    {
      logger.LogError(e, "Uploaded file '{FileName}' could not be indexed.", string.Concat(fileName.Where(c => !char.IsControl(c))));
    }
    finally
    {
      folder.Delete(true);
    }
  }
}
