using System;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// A favorite list of a client.
/// </summary>
public class FavoriteList
{
  /// <summary>
  /// Id of the list.
  /// </summary>
  public Guid Id { get; set; }

  /// <summary>
  /// Name of the list.
  /// </summary>
  public string Name { get; set; } = string.Empty;
}
