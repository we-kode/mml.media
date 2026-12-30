namespace Media.Application.Types.Library;

/// <summary>
/// Results of a change in the library.
/// </summary>
public enum LibraryStatus
{
  /// <summary>
  /// The change was saved.
  /// </summary>
  Saved = 0,

  /// <summary>
  /// An entry does not exist.
  /// </summary>
  NotFound = 1,

  /// <summary>
  /// Another entry has the same value or an entry is still used, so nothing was changed.
  /// </summary>
  Conflict = 2,
}
