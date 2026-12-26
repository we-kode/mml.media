using Media.Application.Constants;
using Media.Application.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Application.Extensions;

/// <summary>
/// Extensions to convert the languages of records between names and stored codes. Several languages are separated by a slash.
/// </summary>
public static class RecordLanguageExtensions
{
  private const char Separator = '/';
  private static readonly char[] Separators = [Separator, ',', ';'];
  private static readonly string[] MusicPrefixes = ["mus", "муз", "instr", "инстр", "інстр"];

  private static readonly Dictionary<string, (RecordLanguage Language, int Position)> Known = RecordLanguages.All
    .SelectMany((language, position) => language.Names.Append(language.Code).Select(name => (name, language, position)))
    .DistinctBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
    .ToDictionary(entry => entry.name, entry => (entry.language, entry.position), StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// Returns the codes of the languages in a fixed order without duplicates. Unsupported languages keep their text and are the last ones.
  /// </summary>
  /// <param name="languages">Names or codes of languages separated by slash, comma or semicolon.</param>
  /// <returns>The codes or null, if there is no language.</returns>
  public static string? ToLanguageCodes(this string? languages)
  {
    var codes = (languages ?? string.Empty)
      .Split(Separators, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
      .Select(text => Find(text) is { } known ? (known.Language.Code, known.Position) : (Code: text, Position: int.MaxValue))
      .Distinct()
      .OrderBy(language => language.Position)
      .ThenBy(language => language.Code, StringComparer.Ordinal)
      .Select(language => language.Code)
      .ToList();
    return codes.Count == 0 ? null : string.Join(Separator, codes);
  }

  /// <summary>
  /// Returns the German names of the languages, which all versions of the apps know.
  /// </summary>
  /// <param name="codes">The stored codes.</param>
  /// <returns>The names separated by a slash.</returns>
  public static string ToLanguageNames(this string? codes) =>
    string.Join(Separator, codes.SplitLanguages().Select(code => Find(code)?.Language.Name ?? code));

  /// <summary>
  /// Returns the single languages of the stored codes.
  /// </summary>
  /// <param name="codes">The stored codes.</param>
  /// <returns>The code of each language.</returns>
  public static string[] SplitLanguages(this string? codes) => string.IsNullOrEmpty(codes) ? [] : codes.Split(Separator);

  /// <summary>
  /// Returns whether the stored single language has the text in one of its names.
  /// </summary>
  /// <param name="code">The stored code.</param>
  /// <param name="text">The searched text.</param>
  /// <returns>True, if the language matches.</returns>
  public static bool LanguageMatches(this string code, string text) =>
    Find(code)?.Language.Matches(text) ?? code.Contains(text, StringComparison.OrdinalIgnoreCase);

  private static (RecordLanguage Language, int Position)? Find(string text)
  {
    if (Known.TryGetValue(text, out var known))
    {
      return known;
    }

    return MusicPrefixes.Any(prefix => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ? Known[RecordLanguages.Music] : null;
  }
}
