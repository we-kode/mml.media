using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Types.Backup;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Media.Application.Models.Backup;

/// <summary>
/// Rule for the folders and file names of new files of the backup.
/// </summary>
public record BackupRule
{
  private const int MaxFolders = 10;
  private const int MaxParts = 30;
  private const int MaxDigits = 10; // of the largest number

  private static readonly BackupPartType[] distinctTypes = [BackupPartType.TrackNumber, BackupPartType.Title, BackupPartType.FileName];

  /// <summary>
  /// The parts of the folders from the outer to the inner one.
  /// </summary>
  public IReadOnlyList<IReadOnlyList<BackupPart>> Folders { get; init; } = [];

  /// <summary>
  /// The parts of the file name without extension.
  /// </summary>
  public IReadOnlyList<BackupPart> FileName { get; init; } = [];

  /// <summary>
  /// Code of the language of the names of months and days of the week.
  /// </summary>
  public string Language { get; init; } = "en";

  /// <summary>
  /// Whether the records of a day easily get the same file name.
  /// </summary>
  public bool HasSimilarNames() => !FileName.Any(part => distinctTypes.Contains(part.Type));

  /// <summary>
  /// Whether folders or file names contain a part of the type.
  /// </summary>
  /// <param name="type">The type.</param>
  public bool Uses(BackupPartType type) => Folders.Append(FileName).Any(parts => parts.Any(part => part.Type == type));

  /// <summary>
  /// Returns whether names can be created with the rule.
  /// </summary>
  public bool IsValid() =>
    Folders is { Count: <= MaxFolders }
    && FileName is { Count: > 0 }
    && Folders.Append(FileName).All(parts => parts is { Count: <= MaxParts } && parts.All(IsValid))
    && IsKnownLanguage();

  private static bool IsValid(BackupPart? part) =>
    part != null
    && Enum.IsDefined(part.Type)
    && Enum.IsDefined(part.Case)
    && (part.Name == null || Enum.IsDefined(part.Name.Value))
    && (part.Type == BackupPartType.Year ? part.Digits is null or 2 or 4 : part.Digits is null or (>= 1 and <= MaxDigits))
    && (part.Type != BackupPartType.Text || !string.IsNullOrEmpty(part.Text))
    && new[] { part.Text, part.Space, part.Fallback }.All(text => text == null || text.All(FileNameExtensions.IsValidInFileName));

  private bool IsKnownLanguage()
  {
    try
    {
      return !string.IsNullOrEmpty(Language) && CultureInfo.GetCultureInfo(Language, true) != null;
    }
    catch (CultureNotFoundException)
    {
      return false;
    }
  }
}
