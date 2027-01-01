using Media.Application.Types.Backup;

namespace Media.Application.Models.Backup;

/// <summary>
/// Part of a folder or file name of the backup.
/// </summary>
public record BackupPart
{
  /// <summary>
  /// The type.
  /// </summary>
  public BackupPartType Type { get; init; }

  /// <summary>
  /// The text of the type <see cref="BackupPartType.Text"/>.
  /// </summary>
  public string? Text { get; init; }

  /// <summary>
  /// Minimum number of digits of numbers, filled with zeros. Larger numbers are never cut. Years have 2 or 4 digits, 4 by default.
  /// </summary>
  public int? Digits { get; init; }

  /// <summary>
  /// Length of the name of the month or the day of the week. Months without it are numbers.
  /// </summary>
  public BackupDateName? Name { get; init; }

  /// <summary>
  /// Letter case of the value.
  /// </summary>
  public BackupLetterCase Case { get; init; }

  /// <summary>
  /// Text replacing the spaces of the value or null to keep them.
  /// </summary>
  public string? Space { get; init; }

  /// <summary>
  /// Text used for a missing value. Without it the part is left out together with the text in front of it.
  /// </summary>
  public string? Fallback { get; init; }
}
