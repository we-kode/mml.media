using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Application.Models.Library;

/// <summary>
/// A language a record can have.
/// </summary>
/// <param name="code">The ISO 639 code.</param>
/// <param name="names">The German, English, Russian and Ukrainian name, followed by other spellings.</param>
public sealed class RecordLanguage(string code, params string[] names)
{
  /// <summary>
  /// The ISO 639 code.
  /// </summary>
  public string Code { get; } = code;

  /// <summary>
  /// The German name, which all versions of the apps know.
  /// </summary>
  public string Name => Names[0];

  /// <summary>
  /// The names in all languages of the apps and other spellings.
  /// </summary>
  public IReadOnlyList<string> Names { get; } = names;

  /// <summary>
  /// Returns whether the code is the text or one of the names contains it.
  /// </summary>
  /// <param name="text">The searched text.</param>
  /// <returns>True, if the language matches.</returns>
  public bool Matches(string text) =>
    Code.Equals(text, StringComparison.OrdinalIgnoreCase) || Names.Any(name => name.Contains(text, StringComparison.OrdinalIgnoreCase));
}
