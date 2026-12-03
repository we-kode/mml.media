namespace Media.Application.Types;

/// <summary>
/// Dimensions the listening statistics can be grouped by.
/// </summary>
public enum StatisticsDimension
{
  /// <summary>
  /// Groups by record.
  /// </summary>
  Record = 1,

  /// <summary>
  /// Groups by the artist of the records.
  /// </summary>
  Artist = 2,

  /// <summary>
  /// Groups by the album of the records.
  /// </summary>
  Album = 3,

  /// <summary>
  /// Groups by the genre of the records.
  /// </summary>
  Genre = 4,

  /// <summary>
  /// Groups by the language of the records.
  /// </summary>
  Language = 5,

  /// <summary>
  /// Groups by livestream.
  /// </summary>
  Livestream = 6,

  /// <summary>
  /// Groups records with a similar title.
  /// </summary>
  TitleGroup = 7,
}
