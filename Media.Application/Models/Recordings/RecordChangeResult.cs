using System.Collections.Generic;

namespace Media.Application.Models.Recordings;

/// <summary>
/// Result of the change of a record. The record is only changed, if the cover was found and there are no errors.
/// </summary>
/// <param name="CoverFound">Whether the chosen cover exists.</param>
/// <param name="Errors">The error codes by the names of the invalid fields.</param>
public record RecordChangeResult(bool CoverFound, IDictionary<string, string> Errors);
