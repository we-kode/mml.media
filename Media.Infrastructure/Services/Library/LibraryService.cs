using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Contracts.Services.Library;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Media.Infrastructure.Transactions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Library;

public class LibraryService(
  ILibraryRepository libraryRepository,
  IFederationJobRepository federationJobRepository,
  IFederationAuditLogger federationAudit) : ILibraryService
{
  public async Task<LibraryResult<LibraryEntry>> Create(LibraryType type, string name)
  {
    if (libraryRepository.FindDuplicate(type, Guid.Empty, name) is { } duplicate)
    {
      return LibraryResult<LibraryEntry>.Conflict(duplicate);
    }

    await libraryRepository.Create(type, name.Trim()).ConfigureAwait(false);
    return LibraryResult<LibraryEntry>.Saved;
  }

  public Task<LibraryResult<LibraryEntry>> Rename(LibraryType type, Guid id, string name) => Change(type, id, [id], async () =>
  {
    if (libraryRepository.FindDuplicate(type, id, name) is { } duplicate)
    {
      return LibraryResult<LibraryEntry>.Conflict(duplicate);
    }

    await libraryRepository.Rename(type, id, name.Trim()).ConfigureAwait(false);
    return LibraryResult<LibraryEntry>.Saved;
  });

  public Task<LibraryResult<LibraryEntry>> Merge(LibraryType type, Guid id, Guid targetId) => id == targetId
    ? Task.FromResult(LibraryResult<LibraryEntry>.NotFound)
    : Change(type, id, [id, targetId], async () =>
    {
      await libraryRepository.Merge(type, id, targetId).ConfigureAwait(false);
      return LibraryResult<LibraryEntry>.Saved;
    });

  public async Task<LibraryResult<LibraryEntry>> Delete(LibraryType type, IReadOnlyCollection<Guid> ids)
  {
    using var scope = LibraryTransaction.Create();
    libraryRepository.Lock(type, ids);
    var used = libraryRepository.Get(type, ids).Where(entry => !entry.IsDeletable).ToList();
    if (used.Count > 0)
    {
      return LibraryResult<LibraryEntry>.Conflict(used);
    }

    await libraryRepository.Delete(type, ids).ConfigureAwait(false);
    scope.Complete();
    return LibraryResult<LibraryEntry>.Saved;
  }

  // changes an entry and sends the changed records to the partners, which received them
  private async Task<LibraryResult<LibraryEntry>> Change(LibraryType type, Guid id, IReadOnlyCollection<Guid> locked, Func<Task<LibraryResult<LibraryEntry>>> change)
  {
    IList<Application.Models.Federation.AuditEntry> pending;
    using (var scope = LibraryTransaction.Create())
    {
      if (!libraryRepository.Lock(type, locked))
      {
        return LibraryResult<LibraryEntry>.NotFound;
      }

      var records = libraryRepository.OwnRecordIds(type, id);
      var result = await change().ConfigureAwait(false);
      if (result.Status != LibraryStatus.Saved)
      {
        return result;
      }

      pending = await federationJobRepository.EnqueueUpdates(records).ConfigureAwait(false);
      scope.Complete();
    }

    await federationAudit.Announce(pending).ConfigureAwait(false);
    return LibraryResult<LibraryEntry>.Saved;
  }
}
