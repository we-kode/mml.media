using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Backup;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Media.Application.Extensions;

/// <summary>
/// Creates the paths of the files of the backup.
/// </summary>
public static class BackupRuleExtensions
{
  private const string Extension = ".mp3";
  private const string DefaultName = "record";
  private const string Opening = "([{";
  private const string Closing = ")]}";

  // most systems allow 255 bytes, the rest is left for the extension and the number of duplicates
  private const int MaxBytes = 235;
  private const int MaxFileNameBytes = 255;
  private const int MaxDuplicates = 1000;

  private static readonly string[] reservedNames =
    ["CON", "PRN", "AUX", "NUL", .. "0123456789¹²³".SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })];

  /// <summary>
  /// Returns the path of the file of a record within the backup folder, separated by slashes. Folders without any value are left out.
  /// </summary>
  /// <param name="rule">The valid rule.</param>
  /// <param name="values">The values of the record.</param>
  public static string CreatePath(this BackupRule rule, BackupValues values)
  {
    var culture = CultureInfo.GetCultureInfo(rule.Language);
    var folders = rule.Folders.Select(parts => CreateName(parts, values, culture)).Where(name => name.Length > 0);
    var fileName = CreateName(rule.FileName, values, culture);
    return string.Join('/', folders.Append((fileName.Length > 0 ? fileName : DefaultName) + Extension));
  }

  /// <summary>
  /// Returns the values of a record for the names of the backup.
  /// </summary>
  /// <param name="record">The record.</param>
  /// <param name="session">Number of its session or null.</param>
  /// <param name="sessionName">Name of its session or null.</param>
  /// <param name="fileName">Name of its uploaded file without extension or null.</param>
  public static BackupValues ToBackupValues(this Record record, int? session, string? sessionName, string? fileName) => new(
    DateOnly.FromDateTime(record.Date.ToLocalTime()), record.TrackNumber, session, sessionName, record.Genre, record.Title, record.Artist, record.Album, record.Language, fileName);

  /// <summary>
  /// Returns the path followed by its variants with a number, which are used for duplicates.
  /// </summary>
  /// <param name="path">The path.</param>
  public static IEnumerable<string> Variants(this string path) =>
    Enumerable.Range(2, MaxDuplicates).Select(number => $"{path[..^Extension.Length]} ({number}){Extension}").Prepend(path);

  /// <summary>
  /// Returns whether the path is the other one or a variant with a number.
  /// </summary>
  /// <param name="path">The path.</param>
  /// <param name="other">The other path.</param>
  public static bool IsVariantOf(this string path, string other) =>
    path == other
    || (path.StartsWith($"{other[..^Extension.Length]} (", StringComparison.Ordinal)
      && path.EndsWith($"){Extension}", StringComparison.Ordinal)
      && int.TryParse(path[(other.Length - Extension.Length + 2)..^(Extension.Length + 1)], NumberStyles.None, CultureInfo.InvariantCulture, out _));

  /// <summary>
  /// Returns whether the path can be used for a file of the backup.
  /// </summary>
  /// <param name="path">The path.</param>
  public static bool IsBackupPath(this string path) =>
    path.IsRelativePath()
    && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
    && path.Split('/').All(name => Encoding.UTF8.GetByteCount(name) <= MaxFileNameBytes);

  private static string CreateName(IEnumerable<BackupPart> parts, BackupValues values, CultureInfo culture)
  {
    var name = new StringBuilder();
    var text = string.Empty;
    var skippedBracket = -1;
    foreach (var part in parts)
    {
      if (part.Type == BackupPartType.Text)
      {
        // the bracket around a missing value is not closed either
        var isClosing = skippedBracket >= 0 && part.Text!.StartsWith(Closing[skippedBracket]);
        text += isClosing ? part.Text![1..] : part.Text;
        skippedBracket = -1;
        continue;
      }

      var value = Value(part, values, culture);
      if (value.Length == 0)
      {
        skippedBracket = text.Length > 0 ? Opening.IndexOf(text[^1]) : -1;
        text = string.Empty;
        continue;
      }

      name.Append(text).Append(value);
      text = string.Empty;
      skippedBracket = -1;
    }

    return Clean(name.Append(text).ToString());
  }

  private static string Value(BackupPart part, BackupValues values, CultureInfo culture)
  {
    var value = part.Type switch
    {
      BackupPartType.Year => part.Digits == 2 ? Number(values.Date.Year % 100, 2) : Number(values.Date.Year, 4),
      BackupPartType.Month => part.Name switch
      {
        BackupDateName.Short => culture.DateTimeFormat.GetAbbreviatedMonthName(values.Date.Month).TrimEnd('.'),
        BackupDateName.Long => culture.DateTimeFormat.GetMonthName(values.Date.Month),
        _ => Number(values.Date.Month, part.Digits),
      },
      BackupPartType.Day => Number(values.Date.Day, part.Digits),
      BackupPartType.Weekday => part.Name == BackupDateName.Short
        ? culture.DateTimeFormat.GetAbbreviatedDayName(values.Date.DayOfWeek).TrimEnd('.')
        : culture.DateTimeFormat.GetDayName(values.Date.DayOfWeek),
      BackupPartType.Session => values.Session > 0 ? Number(values.Session.Value, part.Digits) : null,
      BackupPartType.SessionName => values.SessionName,
      BackupPartType.TrackNumber => values.TrackNumber > 0 ? Number(values.TrackNumber, part.Digits) : null,
      BackupPartType.Genre => values.Genre,
      BackupPartType.Title => values.Title,
      BackupPartType.Artist => values.Artist,
      BackupPartType.Album => values.Album,
      BackupPartType.Language => values.Language,
      BackupPartType.FileName => values.FileName,
      _ => null,
    };

    value = Replace(value ?? string.Empty);
    if (value.Length == 0)
    {
      return part.Fallback ?? string.Empty;
    }

    value = part.Case switch
    {
      BackupLetterCase.Upper => value.ToUpperInvariant(),
      BackupLetterCase.Lower => value.ToLowerInvariant(),
      _ => value,
    };
    return part.Space == null ? value : value.Replace(" ", part.Space);
  }

  private static string Number(int number, int? digits) => number.ToString($"D{digits ?? 1}", CultureInfo.InvariantCulture);

  private static string Replace(string value) =>
    new string([.. string.Concat(value.EnumerateRunes().Where(rune => rune != Rune.ReplacementChar)).Normalize().Select(c => c is '/' or '\\' or ':' or '|' ? '-' : c)]).RemoveInvalidFileNameChars().Trim();

  // names starting with a dot are hidden, names ending with a dot or a space are changed by Windows
  private static string Clean(string name)
  {
    var valid = name.Trim(' ', '.').Shorten(MaxBytes).TrimEnd(' ', '.');
    return reservedNames.Contains(valid.Split('.')[0].TrimEnd(), StringComparer.OrdinalIgnoreCase) ? $"_{valid}" : valid;
  }
}
