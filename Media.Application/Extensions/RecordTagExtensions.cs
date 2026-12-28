using Media.Application.Models;

namespace Media.Application.Extensions;

/// <summary>
/// Creates ID3 tags of records.
/// </summary>
public static class RecordTagExtensions
{
  /// <summary>
  /// Returns an ID3v2.3 tag with the metadata of the record, which is written in front of the audio of an MP3 file.
  /// </summary>
  /// <param name="record">The record.</param>
  /// <param name="cover">The cover or null.</param>
  /// <returns>The bytes of the tag.</returns>
  public static byte[] ToId3Tag(this Record record, byte[]? cover)
  {
    var tag = new TagLib.Id3v2.Tag
    {
      Version = 3,
      Title = record.Title,
      Performers = Values(record.Artist),
      Album = string.IsNullOrWhiteSpace(record.Album) ? null : record.Album,
      Genres = Values(record.Genre),
      Track = (uint)record.TrackNumber,
    };
    tag.SetTextFrame("TLAN", Values(record.Language));
    if (cover?.ToContentType() is { } type)
    {
      tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector(cover)) { MimeType = type, Type = TagLib.PictureType.FrontCover }];
    }

    return tag.Render().Data;
  }

  private static string[] Values(string? value) => string.IsNullOrWhiteSpace(value) ? [] : [value];
}
