using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Application.Extensions;

/// <summary>
/// Extensions to choose between rules, whose albums, artists and genres match the same record.
/// </summary>
public static class CriteriaExtensions
{
  /// <summary>
  /// Orders rules by how specific they are: rules with more criteria first, on equality album, then artist, then genre criteria win and at
  /// last the rule with fewer values.
  /// </summary>
  /// <param name="rules">The rules.</param>
  /// <param name="count">Returns the number of values of each criterion.</param>
  public static IOrderedEnumerable<T> ThenBySpecificity<T>(this IOrderedEnumerable<T> rules, Func<T, (int Albums, int Artists, int Genres)> count) => rules
    .ThenByDescending(rule => Math.Min(count(rule).Albums, 1) + Math.Min(count(rule).Artists, 1) + Math.Min(count(rule).Genres, 1))
    .ThenByDescending(rule => count(rule).Albums > 0)
    .ThenByDescending(rule => count(rule).Artists > 0)
    .ThenByDescending(rule => count(rule).Genres > 0)
    .ThenBy(rule => count(rule).Albums + count(rule).Artists + count(rule).Genres);
}
