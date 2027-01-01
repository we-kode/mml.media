using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Microsoft.AspNetCore.Mvc;

namespace Media.API.Extensions;

/// <summary>
/// Extensions to answer requests with the result of a change in the library.
/// </summary>
public static class LibraryResultExtensions
{
  /// <summary>
  /// Returns the answer for the result, a conflict contains the entries which prevented the change.
  /// </summary>
  /// <param name="controller">The answering controller.</param>
  /// <param name="result">The result.</param>
  public static IActionResult ToResult<T>(this ControllerBase controller, LibraryResult<T> result) => result.Status switch
  {
    LibraryStatus.Saved => controller.Ok(),
    LibraryStatus.NotFound => controller.NotFound(),
    _ => controller.Conflict(result.Conflicts),
  };
}
