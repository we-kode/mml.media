using Media.Application.Models.Library;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Library;

/// <summary>
/// Changes the covers of the cover library with their files and informs partners about changed records.
/// </summary>
public interface ICoverService
{
  /// <summary>
  /// Adds a cover, unless the library contains the image already.
  /// </summary>
  /// <param name="data">The image.</param>
  /// <param name="change">Name of the cover and what it is the default of.</param>
  /// <returns>The result with the cover, which has the image already.</returns>
  Task<LibraryResult<Cover>> Create(byte[] data, CoverChange change);

  /// <summary>
  /// Changes a cover. A new image replaces the old one in all records, unless another cover has it already.
  /// </summary>
  /// <param name="id">Id of the cover.</param>
  /// <param name="data">The new image or empty to keep the image.</param>
  /// <param name="change">Name of the cover and what it is the default of.</param>
  /// <returns>The result with the cover, which has the image already.</returns>
  Task<LibraryResult<Cover>> Update(Guid id, byte[] data, CoverChange change);

  /// <summary>
  /// Replaces a cover in all records by another one and deletes it.
  /// </summary>
  /// <param name="id">Id of the cover to be replaced.</param>
  /// <param name="targetId">Id of the remaining cover.</param>
  Task<LibraryResult<Cover>> Merge(Guid id, Guid targetId);

  /// <summary>
  /// Deletes covers with their files, if none of them is used or a default.
  /// </summary>
  /// <param name="ids">Ids of the covers.</param>
  /// <returns>The result with the covers, which are still used.</returns>
  Task<LibraryResult<Cover>> Delete(IReadOnlyCollection<Guid> ids);
}
