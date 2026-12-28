using System.Transactions;

namespace Media.Infrastructure.Transactions;

/// <summary>
/// Creates the transactions of the library.
/// </summary>
internal static class LibraryTransaction
{
  /// <summary>
  /// Creates a transaction, whose statements see changes committed while it waited for a locked entry.
  /// </summary>
  public static TransactionScope Create() => new(
    TransactionScopeOption.Required,
    new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
    TransactionScopeAsyncFlowOption.Enabled);
}
