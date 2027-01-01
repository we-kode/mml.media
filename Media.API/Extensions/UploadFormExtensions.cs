using Media.Application.Constants.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Backup;
using Media.Application.Models.Recordings;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Extensions;

/// <summary>
/// Reads the form of an upload.
/// </summary>
public static class UploadFormExtensions
{
  private const string FileField = "file";
  private const string GroupsField = "Groups";
  private const string DateField = "LastModifiedDate";
  private const string TagsField = "Tags";
  private const string CoverField = "Cover";
  private const string BackupField = "Backup";

  /// <summary>
  /// Returns the ids of the groups the record is assigned to.
  /// </summary>
  /// <param name="form">The form.</param>
  public static List<Guid> UploadGroups(this IFormCollection form) => [.. form[GroupsField].OfType<string>().Select(Guid.Parse)];

  /// <summary>
  /// Returns the uploaded file, whose content must be disposed.
  /// </summary>
  /// <param name="form">The form.</param>
  public static UploadFile UploadFile(this IFormCollection form)
  {
    var file = form.Files.GetFile(FileField) ?? form.Files[0];
    return new UploadFile(file.FileName, file.OpenReadStream(), DateTime.Parse(form[DateField]!), form.UploadBackup().Backup);
  }

  /// <summary>
  /// Returns the request for the backup, null if none is sent, and whether it is valid.
  /// </summary>
  /// <param name="form">The form.</param>
  public static (UploadBackup? Backup, bool IsValid) UploadBackup(this IFormCollection form)
  {
    var backup = form.TryGetValue(BackupField, out var json) ? Application.Models.Backup.UploadBackup.Parse(json.ToString()) : null;
    return (backup, backup != null || !form.ContainsKey(BackupField));
  }

  /// <summary>
  /// Returns the entered metadata, null if none are sent, or an error code.
  /// </summary>
  /// <param name="form">The form.</param>
  /// <param name="maxCoverSize">Maximum size of the cover in bytes.</param>
  /// <param name="cancellationToken">Cancels the reading.</param>
  public static async Task<(UploadTags? Tags, string? Error)> UploadTags(this IFormCollection form, long maxCoverSize, CancellationToken cancellationToken)
  {
    if (!form.TryGetValue(TagsField, out var json))
    {
      return (null, null);
    }

    if (Application.Models.Recordings.UploadTags.Parse(json.ToString()) is not { } tags)
    {
      return (null, RecordErrors.InvalidTags);
    }

    if (form.Files.GetFile(CoverField) is { } cover)
    {
      tags.Cover = await ReadCover(cover, maxCoverSize, cancellationToken).ConfigureAwait(false);
      return tags.Cover == null ? (null, RecordErrors.Cover) : (tags, null);
    }

    return (tags, null);
  }

  private static async Task<byte[]?> ReadCover(IFormFile cover, long maxSize, CancellationToken cancellationToken)
  {
    if (cover.Length > maxSize)
    {
      return null;
    }

    using var data = new MemoryStream();
    await cover.CopyToAsync(data, cancellationToken).ConfigureAwait(false);
    var image = data.ToArray();
    return image.IsValidCover(maxSize) ? image : null;
  }
}
