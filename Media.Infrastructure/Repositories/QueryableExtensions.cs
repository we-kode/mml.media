using System;
using System.Linq;
using System.Linq.Expressions;

namespace Media.Infrastructure.Repositories;

/// <summary>
/// Filters, which can be inverted.
/// </summary>
public static class QueryableExtensions
{
  /// <summary>
  /// Returns the entries matching the predicate or, if negated, the entries not matching it.
  /// </summary>
  /// <param name="query">The entries.</param>
  /// <param name="negate">Whether the entries not matching the predicate are returned.</param>
  /// <param name="predicate">The condition of the filter.</param>
  /// <returns>The filtered entries.</returns>
  public static IQueryable<T> Where<T>(this IQueryable<T> query, bool negate, Expression<Func<T, bool>> predicate)
  {
    return query.Where(negate ? Expression.Lambda<Func<T, bool>>(Expression.Not(predicate.Body), predicate.Parameters) : predicate);
  }
}
