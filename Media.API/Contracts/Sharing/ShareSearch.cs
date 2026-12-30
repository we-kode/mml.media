using Media.Application.Constants.Recordings;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.API.Contracts.Sharing;

/// <summary>
/// Filters of a shared search, as they are set in the app.
/// </summary>
public class ShareSearch
{
  private const int MaxValues = 1000;
  private const int MaxValueLength = 500;
  private static readonly string[] ExcludableTags = [FilterNames.Artists, FilterNames.Genres, FilterNames.Albums, FilterNames.Languages];

  /// <summary>
  /// Text filter of the search.
  /// </summary>
  public string? Q { get; set; }

  /// <summary>
  /// Ids of the filtered artists.
  /// </summary>
  public List<string> Artist { get; set; } = [];

  /// <summary>
  /// Names of the filtered artists.
  /// </summary>
  public List<string> ArtistName { get; set; } = [];

  /// <summary>
  /// Ids of the filtered genres.
  /// </summary>
  public List<string> Genre { get; set; } = [];

  /// <summary>
  /// Names of the filtered genres.
  /// </summary>
  public List<string> GenreName { get; set; } = [];

  /// <summary>
  /// Ids of the filtered albums.
  /// </summary>
  public List<string> Album { get; set; } = [];

  /// <summary>
  /// Names of the filtered albums.
  /// </summary>
  public List<string> AlbumName { get; set; } = [];

  /// <summary>
  /// Ids of the filtered languages.
  /// </summary>
  public List<string> Language { get; set; } = [];

  /// <summary>
  /// Start date of the filtered period.
  /// </summary>
  public string? From { get; set; }

  /// <summary>
  /// End date of the filtered period.
  /// </summary>
  public string? To { get; set; }

  /// <summary>
  /// Tags whose values are excluded: artists, genres, albums or languages.
  /// </summary>
  public List<string> Exclude { get; set; } = [];

  /// <summary>
  /// Returns the filters with sorted values, so equal searches get the same token.
  /// </summary>
  /// <returns>The sorted filters or null, if they are empty, too many or too long.</returns>
  public ShareSearch? ToCanonical()
  {
    List<List<string>> lists = [Artist, ArtistName, Genre, GenreName, Album, AlbumName, Language];
    var values = lists.SelectMany(l => l).Concat(new[] { Q, From, To }.OfType<string>()).ToList();
    if (values.Count == 0 || values.Count > MaxValues || values.Any(v => v.Length > MaxValueLength) || Exclude.Except(ExcludableTags).Any())
    {
      return null;
    }

    return new ShareSearch
    {
      Q = Q,
      Artist = Sorted(Artist),
      ArtistName = Sorted(ArtistName),
      Genre = Sorted(Genre),
      GenreName = Sorted(GenreName),
      Album = Sorted(Album),
      AlbumName = Sorted(AlbumName),
      Language = Sorted(Language),
      From = From,
      To = To,
      Exclude = [.. Sorted(Exclude).Distinct()],
    };
  }

  private static List<string> Sorted(List<string> values) => [.. values.Order(StringComparer.Ordinal)];
}
