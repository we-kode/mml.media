using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using System;
using System.IO;
using System.Linq;

namespace Media.Application.Extensions;

/// <summary>
/// Creates ID3 tags of records.
/// </summary>
public static class RecordTagExtensions
{
  private const string LanguageFrame = "TLAN";
  private const string BackupField = "MML_BACKUP";

  /// <summary>
  /// Returns an ID3v2.3 tag with the metadata of the record, which is written in front of the audio of an MP3 file.
  /// </summary>
  /// <param name="record">The record.</param>
  /// <param name="cover">The cover or null.</param>
  /// <returns>The bytes of the tag.</returns>
  public static byte[] ToId3Tag(this Record record, byte[]? cover)
  {
    var tag = new TagLib.Id3v2.Tag { Version = 3 };
    record.WriteTo(tag, tag, cover);
    return tag.Render().Data;
  }

  /// <summary>
  /// Returns an ID3v2.3 tag for the file of the record in the backup, which also contains the year and a mark, by which the file is recognized.
  /// </summary>
  /// <param name="record">The record.</param>
  /// <param name="cover">The cover or null.</param>
  /// <param name="mark">The mark.</param>
  /// <returns>The bytes of the tag.</returns>
  public static byte[] ToBackupTag(this Record record, byte[]? cover, string mark)
  {
    var tag = new TagLib.Id3v2.Tag { Version = 3 };
    record.WriteTo(tag, tag, cover, mark);
    return tag.Render().Data;
  }

  /// <summary>
  /// Replaces the metadata in an MP3 file of the backup. Its audio and its other tags are kept.
  /// </summary>
  /// <param name="record">The record.</param>
  /// <param name="path">Path of the file.</param>
  /// <param name="cover">The cover or null.</param>
  /// <param name="mark">The mark, by which the file is recognized.</param>
  public static void WriteBackupTags(this Record record, string path, byte[]? cover, string mark)
  {
    using var file = TagLib.File.Create(path);
    record.WriteTo(file.Tag, (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true), cover, mark);
    if (!file.TagTypesOnDisk.HasFlag(TagLib.TagTypes.Id3v1))
    {
      file.RemoveTags(TagLib.TagTypes.Id3v1);
    }

    file.Save();
  }

  /// <summary>
  /// Returns the mark of an MP3 file of the backup or null, if it has none.
  /// </summary>
  /// <param name="path">Path of the file.</param>
  public static string? ReadBackupMark(string path)
  {
    try
    {
      using var file = TagLib.File.Create(path);
      return file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag tag ? TagLib.Id3v2.UserTextInformationFrame.Get(tag, BackupField, false)?.Text.FirstOrDefault() : null;
    }
    catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException)
    {
      return null;
    }
  }

  private static void WriteTo(this Record record, TagLib.Tag tag, TagLib.Id3v2.Tag id3, byte[]? cover, string? mark = null)
  {
    tag.Title = record.Title;
    tag.Performers = Values(record.Artist);
    tag.Album = string.IsNullOrWhiteSpace(record.Album) ? null : record.Album;
    tag.Genres = Values(record.Genre);
    tag.Track = (uint)record.TrackNumber;
    id3.SetTextFrame(LanguageFrame, Values(record.Language));

    var others = tag.Pictures.Where(picture => picture.Type != TagLib.PictureType.FrontCover);
    tag.Pictures = cover?.ToContentType() is { } type
      ? [new TagLib.Picture(new TagLib.ByteVector(cover)) { MimeType = type, Type = TagLib.PictureType.FrontCover }, .. others]
      : [.. others];

    if (mark != null)
    {
      tag.Year = (uint)record.Date.ToLocalTime().Year;
      TagLib.Id3v2.UserTextInformationFrame.Get(id3, BackupField, true).Text = [mark];
    }
  }

  private static string[] Values(string? value) => string.IsNullOrWhiteSpace(value) ? [] : [value];
}
