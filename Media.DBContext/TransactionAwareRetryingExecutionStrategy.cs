using Microsoft.EntityFrameworkCore.Storage;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using System;
using System.Collections.Generic;
using System.Transactions;

namespace Media.DBContext;

/// <summary>
/// Retries database operations on transient failures, unless they run inside an ambient <see cref="TransactionScope"/>.
/// Operations inside a transaction scope are executed once, so the whole transaction fails and rolls back instead of
/// retrying a single statement of it.
/// </summary>
/// <param name="dependencies">Dependencies of the execution strategy.</param>
/// <param name="maxRetryCount">Maximum number of retries.</param>
/// <param name="maxRetryDelay">Maximum delay between retries.</param>
/// <param name="errorCodesToAdd">Additional PostgreSQL error codes, which are treated as transient.</param>
public class TransactionAwareRetryingExecutionStrategy(
  ExecutionStrategyDependencies dependencies,
  int maxRetryCount,
  TimeSpan maxRetryDelay,
  ICollection<string>? errorCodesToAdd)
  : NpgsqlRetryingExecutionStrategy(dependencies, maxRetryCount, maxRetryDelay, errorCodesToAdd)
{
  /// <inheritdoc/>
  public override bool RetriesOnFailure => base.RetriesOnFailure && Transaction.Current == null;

  /// <inheritdoc/>
  protected override bool ShouldRetryOn(Exception? exception) => Transaction.Current == null && base.ShouldRetryOn(exception);
}
