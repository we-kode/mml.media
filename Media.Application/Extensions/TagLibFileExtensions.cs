using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using System.Linq;

namespace Media.Application.Extensions
{
  public static class TagLibFileExtensions
  {
    /// <summary>
    /// Returns the language of the file as stored in its tags.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The language or null, if it is not set.</returns>
    public static string? LanguageTag(this TagLib.File? file)
    {
      if (file == null)
      {
        return null;
      }

      string?[] languages =
      [
        file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3 && id3.GetFrames("TLAN").Any() ? id3.GetTextAsString("TLAN") : null,
        file.GetTag(TagLib.TagTypes.Xiph) is TagLib.Ogg.XiphComment xiph ? xiph.GetFirstField("LANGUAGE") : null,
        file.GetTag(TagLib.TagTypes.Apple) is TagLib.Mpeg4.AppleTag apple ? apple.GetDashBox("com.apple.iTunes", "LANGUAGE") : null,
      ];
      return languages.FirstOrDefault(language => !string.IsNullOrWhiteSpace(language));
    }

    /// <summary>
    /// Returns the metadata of the file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="probe">The audio of the file, whose tags are used, if TagLib does not read them, or null.</param>
    /// <returns>The metadata.</returns>
    public static RecordTags RecordTags(this TagLib.File file, AudioProbe? probe = null)
    {
      var track = (int)file.Tag.Track;
      if (track == 0 && probe?.Tag("track") is { } number)
      {
        _ = int.TryParse(number.Split('/')[0], out track);
      }

      return new RecordTags(
        Set(file.Tag.Title) ?? probe?.Tag("title"),
        Set(file.Tag.FirstPerformer) ?? probe?.Tag("artist"),
        Set(file.Tag.Album) ?? probe?.Tag("album"),
        Set(file.Tag.FirstGenre) ?? probe?.Tag("genre"),
        file.LanguageTag(),
        track,
        file.Tag.Pictures.Length > 0);
    }

    private static string? Set(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
  }
}
