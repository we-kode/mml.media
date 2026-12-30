using Media.Application.Models.ClientAccess;
using System.Collections.Generic;

namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// Changes of the favorites of the requesting client, applied in the given order.
/// </summary>
public class FavoriteChangesRequest
{
  /// <summary>
  /// The changes.
  /// </summary>
  public IList<FavoriteChange> Changes { get; set; } = [];
}
