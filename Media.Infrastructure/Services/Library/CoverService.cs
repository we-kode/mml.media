using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Federation;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Contracts.Services.Library;
using Media.Application.Extensions;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Infrastructure.Transactions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Library;

public class CoverService(
  ICoverRepository coverRepository,
  ICoverLoader coverLoader,
  IFederationJobRepository federationJobRepository,
  IFederationAuditLogger federationAudit) : ICoverService
{
  public async Task<LibraryResult<Cover>> Create(byte[] data, CoverChange change)
  {
    var fileName = data.ToFileName();
    using var scope = LibraryTransaction.Create();
    if (coverRepository.Find(fileName) is { } existing)
    {
      return LibraryResult<Cover>.Conflict(existing);
    }

    await coverRepository.Ensure(fileName).ConfigureAwait(false);
    await coverLoader.Save(data, fileName).ConfigureAwait(false);
    await coverRepository.Update(coverRepository.Find(fileName)!.CoverId, change).ConfigureAwait(false);
    scope.Complete();
    return LibraryResult<Cover>.Saved;
  }

  public async Task<LibraryResult<Cover>> Update(Guid id, byte[] data, CoverChange change)
  {
    string? replaced = null;
    IList<AuditEntry> pending = [];
    using (var scope = LibraryTransaction.Create())
    {
      if (!coverRepository.Lock([id]))
      {
        return LibraryResult<Cover>.NotFound;
      }

      var cover = coverRepository.Get([id])[0];
      if (data.Length > 0 && data.ToFileName() is var fileName && fileName != cover.FileName)
      {
        if (coverRepository.Find(fileName) is { } existing)
        {
          return LibraryResult<Cover>.Conflict(existing);
        }

        var records = coverRepository.OwnRecordIds(cover.FileName);
        await coverLoader.Save(data, fileName).ConfigureAwait(false);
        await coverRepository.ReplaceFile(id, fileName).ConfigureAwait(false);
        pending = await federationJobRepository.EnqueueUpdates(records).ConfigureAwait(false);
        replaced = cover.FileName;
      }

      await coverRepository.Update(id, change).ConfigureAwait(false);
      scope.Complete();
    }

    DeleteFiles(replaced);
    await federationAudit.Announce(pending).ConfigureAwait(false);
    return LibraryResult<Cover>.Saved;
  }

  public async Task<LibraryResult<Cover>> Merge(Guid id, Guid targetId)
  {
    string replaced;
    IList<AuditEntry> pending;
    using (var scope = LibraryTransaction.Create())
    {
      if (id == targetId || !coverRepository.Lock([id, targetId]))
      {
        return LibraryResult<Cover>.NotFound;
      }

      replaced = coverRepository.Get([id])[0].FileName;
      var records = coverRepository.OwnRecordIds(replaced);
      await coverRepository.Merge(id, targetId).ConfigureAwait(false);
      pending = await federationJobRepository.EnqueueUpdates(records).ConfigureAwait(false);
      scope.Complete();
    }

    DeleteFiles(replaced);
    await federationAudit.Announce(pending).ConfigureAwait(false);
    return LibraryResult<Cover>.Saved;
  }

  public async Task<LibraryResult<Cover>> Delete(IReadOnlyCollection<Guid> ids)
  {
    IList<Cover> covers;
    using (var scope = LibraryTransaction.Create())
    {
      coverRepository.Lock(ids);
      covers = coverRepository.Get(ids);
      var used = covers.Where(cover => !cover.IsDeletable).ToList();
      if (used.Count > 0)
      {
        return LibraryResult<Cover>.Conflict(used);
      }

      await coverRepository.Delete(ids).ConfigureAwait(false);
      scope.Complete();
    }

    DeleteFiles([.. covers.Select(cover => cover.FileName)]);
    return LibraryResult<Cover>.Saved;
  }

  // a file may be used again meanwhile, because it is named by its content
  private void DeleteFiles(params string?[] fileNames)
  {
    var used = coverRepository.UsedFiles();
    foreach (var fileName in fileNames.OfType<string>().Where(name => !used.Contains(name)))
    {
      coverLoader.Delete(fileName);
    }
  }
}
