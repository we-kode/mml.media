namespace Media.Application.Constants;

/// <summary>
/// Error codes of invalid metadata, for which the admin app shows a text.
/// </summary>
public static class RecordErrors
{
  /// <summary>The language is missing or unknown.</summary>
  public const string Language = "uploadInvalidLanguage";

  /// <summary>The title is missing.</summary>
  public const string Title = "uploadInvalidTitle";

  /// <summary>The track number is missing.</summary>
  public const string Number = "uploadInvalidNumber";

  /// <summary>The cover is missing.</summary>
  public const string Cover = "uploadInvalidCover";

  /// <summary>The artist is missing.</summary>
  public const string Artist = "uploadInvalidArtist";

  /// <summary>The album is missing.</summary>
  public const string Album = "uploadInvalidAlbum";

  /// <summary>The album is not accepted.</summary>
  public const string Albums = "uploadInvalidAlbums";

  /// <summary>The genre is missing.</summary>
  public const string Genre = "uploadInvalidGenre";

  /// <summary>The genre is not accepted.</summary>
  public const string Genres = "uploadInvalidGenres";

  /// <summary>The file name does not have the expected format.</summary>
  public const string FileName = "uploadInvalidFilenameFormat";

  /// <summary>The file is no readable MP3 file.</summary>
  public const string Format = "INVALID_FORMAT_MP3";
}
