using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Media.Application.Extensions;

/// <summary>
/// Creates file names, which are valid on every system.
/// </summary>
public static class FileNameExtensions
{
  private static readonly char[] Invalid = [.. Path.GetInvalidFileNameChars().Union(@"\/:*?""<>|")];

  /// <summary>
  /// Returns whether the character can be used in file names on every system.
  /// </summary>
  /// <param name="character">The character.</param>
  public static bool IsValidInFileName(this char character) => !Invalid.Contains(character) && !char.IsControl(character);

  /// <summary>
  /// Returns the text without characters, which are invalid in file names, so no name becomes a path.
  /// </summary>
  /// <param name="text">The text.</param>
  public static string RemoveInvalidFileNameChars(this string text) => new([.. text.Where(IsValidInFileName)]);

  /// <summary>
  /// Returns whether the path is separated by slashes and stays below the folder it belongs to.
  /// </summary>
  /// <param name="path">The path.</param>
  public static bool IsRelativePath(this string path) =>
    path.Split('/').All(name => !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") && name.All(IsValidInFileName));

  /// <summary>
  /// Returns the beginning of the text, which needs at most the given number of bytes. Characters of several code points are not split.
  /// </summary>
  /// <param name="text">The text.</param>
  /// <param name="maxBytes">Maximum size in bytes.</param>
  public static string Shorten(this string text, int maxBytes)
  {
    var elements = StringInfo.GetTextElementEnumerator(text);
    var result = new StringBuilder();
    var bytes = 0;
    while (elements.MoveNext())
    {
      var element = elements.GetTextElement();
      bytes += Encoding.UTF8.GetByteCount(element);
      if (bytes > maxBytes)
      {
        break;
      }

      result.Append(element);
    }

    return result.ToString().TrimEnd();
  }
}
