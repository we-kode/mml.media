using System.Text.RegularExpressions;

namespace Media.Application.Extensions;

/// <summary>
/// Extensions to compare titles of records.
/// </summary>
public static partial class TitleExtensions
{
  /// <summary>
  /// Returns the title reduced to its core, so different versions of the same title are equal.
  /// Removes the case, leading track numbers, text in brackets, version suffixes like "- live" or "- remastered 2011", punctuation and repeated whitespace.
  /// Returns the trimmed lower case title if nothing remains.
  /// </summary>
  /// <param name="title">The title of a record.</param>
  public static string NormalizedTitle(this string title)
  {
    var normalized = title.ToLowerInvariant();
    normalized = Brackets().Replace(normalized, " ");
    normalized = VersionSuffix().Replace(normalized, string.Empty);
    normalized = TrackNumber().Replace(normalized, string.Empty);
    normalized = Punctuation().Replace(normalized, " ");
    normalized = Whitespace().Replace(normalized, " ").Trim();
    return normalized.Length > 0 ? normalized : title.Trim().ToLowerInvariant();
  }

  [GeneratedRegex(@"[\(\[\{][^\)\]\}]*[\)\]\}]?")]
  private static partial Regex Brackets();

  [GeneratedRegex(@"\s[-–—:]\s*(live|remaster(ed)?|radio edit|edit|version|mix|remix|mono|stereo|acoustic|demo|instrumental)\b.*$")]
  private static partial Regex VersionSuffix();

  [GeneratedRegex(@"^\s*\d{1,3}\s*([.\-–_)]\s*|\s+)")]
  private static partial Regex TrackNumber();

  [GeneratedRegex(@"[^\p{L}\p{N}]+")]
  private static partial Regex Punctuation();

  [GeneratedRegex(@"\s+")]
  private static partial Regex Whitespace();
}
