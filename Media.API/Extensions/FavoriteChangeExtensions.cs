using Media.Application.Models.ClientAccess;
using Media.Application.Types.ClientAccess;
using Media.DBContext.Constants;
using System;
using System.Collections.Generic;

namespace Media.API.Extensions;

/// <summary>
/// Checks the changes of favorites sent by clients.
/// </summary>
public static class FavoriteChangeExtensions
{
  /// <summary>
  /// Largest number of changes in one request.
  /// </summary>
  public const int MaxChanges = 500;

  /// <summary>
  /// Returns the changes with shortened names and titles, or null if the changes are invalid.
  /// </summary>
  /// <param name="changes">The changes to be checked.</param>
  public static IList<FavoriteChange>? Normalize(this IList<FavoriteChange>? changes)
  {
    if (changes == null || changes.Count == 0 || changes.Count > MaxChanges)
    {
      return null;
    }

    foreach (var change in changes)
    {
      var valid = change.ListId != Guid.Empty && change.Type switch
      {
        FavoriteChangeType.UpsertList => !string.IsNullOrWhiteSpace(change.Name),
        FavoriteChangeType.DeleteList => true,
        FavoriteChangeType.AddEntry => change.RecordId is Guid id && id != Guid.Empty
          && !string.IsNullOrWhiteSpace(change.Checksum) && change.Checksum.Length <= FavoriteLimits.Checksum,
        FavoriteChangeType.RemoveEntry => change.RecordId is Guid id && id != Guid.Empty,
        _ => false,
      };
      if (!valid)
      {
        return null;
      }

      change.Name = Shorten(change.Name?.Trim(), FavoriteLimits.Name);
      change.Title = Shorten(change.Title, FavoriteLimits.Title);
    }

    return [.. changes];
  }

  private static string? Shorten(string? value, int length) => value == null || value.Length <= length ? value : value[..length];
}
