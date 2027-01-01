using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Recordings;

public class RecordChangeService(ICoverRepository coverRepository, IRecordValidator recordValidator, IRecordService recordService) : IRecordChangeService
{
  public async Task<RecordChangeResult> Apply(RecordChange change)
  {
    var record = change.Record;
    if (change.CoverId is { } coverId)
    {
      record.Cover = coverRepository.Get([coverId]).FirstOrDefault()?.FileName;
      if (record.Cover == null)
      {
        return new RecordChangeResult(false, new Dictionary<string, string>());
      }
    }

    var errors = change.ChangesMetadata && change.Existing.OwnerInstance == Env.INSTANCE
      ? recordValidator.Validate(new RecordTags(record.Title, record.Artist, record.Album, record.Genre, record.Language, record.TrackNumber, HasCover(change)))
      : new Dictionary<string, string>();
    if (errors.Count == 0)
    {
      await recordService.Update(record, change.Cover, change.RemoveCover).ConfigureAwait(false);
    }

    return new RecordChangeResult(true, errors);
  }

  private static bool HasCover(RecordChange change) =>
    change.Cover.Length > 0 || change.Record.Cover != null || (!change.RemoveCover && !string.IsNullOrEmpty(change.Existing.Cover));
}
