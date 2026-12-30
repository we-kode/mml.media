using Media.Application.Types.Library;
using System.Collections.Generic;

namespace Media.Application.Models.Library;

/// <summary>
/// Result of a change in the library.
/// </summary>
/// <typeparam name="T">Type of the changed entries.</typeparam>
/// <param name="Status">Whether the change was saved.</param>
/// <param name="Conflicts">The entries, which prevented the change.</param>
public record LibraryResult<T>(LibraryStatus Status, IList<T> Conflicts)
{
  /// <summary>
  /// The change was saved.
  /// </summary>
  public static readonly LibraryResult<T> Saved = new(LibraryStatus.Saved, []);

  /// <summary>
  /// An entry does not exist.
  /// </summary>
  public static readonly LibraryResult<T> NotFound = new(LibraryStatus.NotFound, []);

  /// <summary>
  /// The entries prevented the change.
  /// </summary>
  /// <param name="conflicts">Entries with the same value or entries, which are still used.</param>
  public static LibraryResult<T> Conflict(params IList<T> conflicts) => new(LibraryStatus.Conflict, conflicts);
}
