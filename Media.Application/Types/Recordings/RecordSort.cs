namespace Media.Application.Types.Recordings;

/// <summary>
/// Order of the list of records.
/// </summary>
public enum RecordSort
{
  /// <summary>
  /// Newest day first, the records of a day in the order they were recorded.
  /// </summary>
  Date = 0,

  /// <summary>
  /// By the name of the album, records without album last, newest first within an album.
  /// </summary>
  Album = 1,

  /// <summary>
  /// By the name of the artist, records without artist last, newest first within an artist.
  /// </summary>
  Artist = 2,

  /// <summary>
  /// By the name of the genre, records without genre last, newest first within a genre.
  /// </summary>
  Genre = 3,

  /// <summary>
  /// By the name of the language, records without language last, newest first within a language.
  /// </summary>
  Language = 4,
}
