using Media.Application.Constants.Library;
using Media.Application.Models.Library;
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
  // codes used by Whisper for supported languages, which have another ISO 639 code
  private static readonly Dictionary<string, string> DetectedCodes = new(StringComparer.OrdinalIgnoreCase) { ["jw"] = "jv", ["nn"] = "no", ["nb"] = "no", ["tl"] = "fil", ["iw"] = "he" };
  // the languages of the Whisper models
  private static readonly HashSet<string> TranscribedCodes = [..
    ("en zh de es ru ko fr ja pt tr pl ca nl ar sv it id hi fi vi he uk el ms cs ro da hu ta no th ur hr bg lt la mi ml cy sk te fa lv bn sr az sl kn et mk "
    + "br eu is hy ne mn bs kk sq sw gl mr pa si km sn yo so af oc ka be tg sd gu am yi lo uz fo ht ps tk nn mt sa lb my bo tl mg as tt haw ln ha ba jw su").Split(' ')];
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
  /// Returns whether all languages are supported and none of them is unknown.
  /// </summary>
  /// <param name="languages">Names or codes of languages separated by slash, comma or semicolon.</param>
  public static bool IsKnownLanguage(this string? languages) =>
    languages.ToLanguageCodes().SplitLanguages() is { Length: > 0 } codes && codes.All(code => code != RecordLanguages.Unknown && Known.ContainsKey(code));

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

  /// <summary>
  /// Returns the German names of the spoken languages an AI model detected. Unsupported languages are left out.
  /// </summary>
  /// <param name="languages">Codes, also with region, or names of the languages.</param>
  /// <returns>The names separated by a slash or null, if no language is supported.</returns>
  public static string? ToDetectedLanguageNames(this IEnumerable<string> languages)
  {
    var codes = languages
      .Select(language => language.Trim())
      .Select(language => Known.TryGetValue(language, out var known) || Known.TryGetValue(language.Split('-', '_')[0], out known)
        || (DetectedCodes.TryGetValue(language, out var code) && Known.TryGetValue(code, out known)) ? known.Language.Code : null)
      .OfType<string>()
      .Where(code => code is not (RecordLanguages.Music or RecordLanguages.Unknown));
    return string.Join(Separator, codes).ToLanguageCodes()?.ToLanguageNames();
  }

  /// <summary>
  /// Returns the code by which Whisper models know the only language of a record.
  /// </summary>
  /// <param name="codes">The stored codes.</param>
  /// <returns>The code or null, if the record has no or several languages or the models do not know the language.</returns>
  public static string? ToTranscriptionLanguage(this string? codes)
  {
    if (codes.ToLanguageCodes().SplitLanguages() is not [var code])
    {
      return null;
    }

    code = code switch { "jv" => "jw", "fil" => "tl", _ => code };
    return TranscribedCodes.Contains(code) ? code : null;
  }

  private static (RecordLanguage Language, int Position)? Find(string text)
  {
    if (Known.TryGetValue(text, out var known))
    {
      return known;
    }

    return MusicPrefixes.Any(prefix => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ? Known[RecordLanguages.Music] : null;
  }
}
