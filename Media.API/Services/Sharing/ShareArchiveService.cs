using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Recordings;
using Media.Infrastructure.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

public class ShareArchiveService(IRecordRepository recordRepository, ICoverLoader coverLoader) : IShareArchiveService
{
  public RecordStream? Open(Guid recordId)
  {
    try
    {
      return recordRepository.StreamRecord(recordId);
    }
    catch (Exception e) when (e is IOException or InvalidOperationException)
    {
      return null;
    }
  }

  public async Task<Stream> Tag(RecordStream stream, Record record)
  {
    if (ShareFileNames.Extension(stream.MimeType) != ".mp3")
    {
      return stream.Stream;
    }

    var cover = string.IsNullOrEmpty(record.Cover) ? null : await coverLoader.Load(record.Cover).ConfigureAwait(false);
    return new PrefixedStream(record.ToId3Tag(cover), stream.Stream);
  }

  public async Task WriteZip(IEnumerable<Guid> recordIds, Stream target, CancellationToken cancellationToken)
  {
    var names = new HashSet<string>();
    using var archive = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);
    foreach (var record in recordRepository.GetRecordsByIds(recordIds).OrderBy(r => r.Title))
    {
      var stream = Open(record.RecordId);
      if (stream == null)
      {
        continue;
      }

      using (var tagged = await Tag(stream, record).ConfigureAwait(false))
      {
        var entry = archive.CreateEntry(ShareFileNames.Create(stream, names), CompressionLevel.NoCompression);
        using var entryStream = entry.Open();
        await tagged.CopyToAsync(entryStream, cancellationToken).ConfigureAwait(false);
      }
    }
  }
}
