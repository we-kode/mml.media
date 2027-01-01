using Media.Application.Types.Recordings;
using Microsoft.AspNetCore.Mvc;

namespace Media.API.Extensions;

/// <summary>
/// Maps the access to a record to the answer of an endpoint.
/// </summary>
public static class RecordAccessExtensions
{
  /// <summary>
  /// Returns the answer refusing the request.
  /// </summary>
  /// <param name="access">The access of the requester.</param>
  /// <returns>404 or 403, null if the access is granted.</returns>
  public static ActionResult? ToRefusal(this RecordAccess access) => access switch
  {
    RecordAccess.NotFound => new NotFoundResult(),
    RecordAccess.Denied => new ForbidResult(),
    _ => null,
  };
}
