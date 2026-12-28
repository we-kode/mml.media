using System;
using System.Collections.Generic;

namespace Media.Application.Models.Library;

/// <summary>
/// New values of a cover.
/// </summary>
/// <param name="Name">Name of the cover or null to remove it.</param>
/// <param name="Genres">Ids of the genres the cover is the default of.</param>
/// <param name="Artists">Ids of the artists the cover is the default of.</param>
/// <param name="Albums">Ids of the albums the cover is the default of.</param>
public record CoverChange(string? Name, IList<Guid> Genres, IList<Guid> Artists, IList<Guid> Albums);
