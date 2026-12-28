using Media.Application.Models;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services;

/// <summary>
/// Applies the changes of records made by admins.
/// </summary>
public interface IRecordChangeService
{
  /// <summary>
  /// Validates and stores the change of a record. Metadata of records owned by another instance are neither validated nor changed.
  /// </summary>
  /// <param name="change">The change.</param>
  Task<RecordChangeResult> Apply(RecordChange change);
}
