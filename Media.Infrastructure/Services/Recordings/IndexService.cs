using ByteDev.Crypto;
using ByteDev.Crypto.Hashing;
using ByteDev.Crypto.Hashing.Algorithms;
using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services.Recordings;

public class IndexService(ISettingRepository settingsRepository,
  IRecordRepository recordRepository,
  IRecordService recordsService,
  IGenreRepository genresRepository,
  ICoverLoader coverLoader,
  ICoverRepository coverRepository,
  IAudioConverter audioConverter,
  IFederationSyncService federationSyncService,
  IRecordPeaksService peaksService) : IIndexService
{

  // MP3 files need a higher bitrate than newer formats to sound as good
  private const int MinSourceBitrate = 128;

  private static readonly string[] losslessCodecs = ["flac", "alac"];

  private readonly FileChecksumService checksumService = new(new Sha1Algorithm(), EncodingType.Hex);
  private const string Mp3Codec = "mp3";

  public async Task IndexFile(string fileName, DateTime modifiedAt, List<Guid> groups, UploadTags? tags, UploadBackup? backup = null)
  {
    var inputPath = Path.Combine(RecordPaths.Uploads, fileName);

    if (!File.Exists(inputPath))
    {
      return;
    }

    // calculate new file name.
    var outputFileName = checksumService.Calculate(inputPath);
    var outputPath = RecordPaths.Library;
    var outputFilePath = $"{outputPath}{outputFileName}";

    // if file is indexed already skip
    if (File.Exists($"{outputPath}{outputFileName}") && recordRepository.IsIndexed(outputFileName))
    {
      DeleteFile(inputPath);
      return;
    }

    var probe = await audioConverter.Probe(inputPath, CancellationToken.None).ConfigureAwait(false)
      ?? throw new InvalidDataException("The file has no readable audio.");
    var isMp3 = probe.Codec == Mp3Codec && Path.GetExtension(fileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase);
    var originalFileName = Path.GetFileNameWithoutExtension(fileName);
    var metadata = tags == null
      ? await ReadTags(inputPath, isMp3, probe, originalFileName, modifiedAt).ConfigureAwait(false)
      : await FromTags(tags).ConfigureAwait(false);
    metadata.OriginalFileName = originalFileName;
    metadata.Backup = backup;
    metadata.PhysicalFilePath = outputPath;
    metadata.Checksum = outputFileName;
    metadata.Duration = probe.Duration;

    var bitrate = Bitrate(metadata.Genre);
    if (!isMp3 && !IsLossless(probe) && probe.BitRateKbs > 0)
    {
      bitrate = Math.Min(bitrate, Math.Max(MinSourceBitrate, probe.BitRateKbs));
    }

    if (!isMp3 || probe.BitRateKbs > bitrate)
    {
      // a failed conversion leaves no incomplete file in the library
      var convertedPath = $"{inputPath}.converted";
      await audioConverter.ToMp3(inputPath, convertedPath, bitrate, CancellationToken.None).ConfigureAwait(false);
      metadata.Duration = (await audioConverter.Probe(convertedPath, CancellationToken.None).ConfigureAwait(false))?.Duration ?? probe.Duration;
      File.Move(convertedPath, outputFilePath, true);
    }
    else
    {
      bitrate = probe.BitRateKbs;
      RemoveTags(inputPath);
      File.Copy(inputPath, outputFilePath, true);
    }

    // remove original file
    DeleteFile(inputPath);
    metadata.Bitrate = bitrate;

    // save indexed file
    await recordsService.SaveMetaData(metadata, groups);

    // send new record to partners with matching rules.
    var recordId = recordRepository.GetRecordIdByChecksum(metadata.Checksum);
    if (recordId.HasValue)
    {
      // the waveform is ready with the first playback
      await peaksService.Measure(recordId.Value, CancellationToken.None);
      await federationSyncService.Synchronize([recordId.Value]);
    }
  }

  public bool IsIndexed(string path)
  {
    var checksum = checksumService.Calculate(path);
    return File.Exists(Path.Combine(RecordPaths.Library, checksum)) && recordRepository.IsIndexed(checksum);
  }

  private async Task<RecordMetaData> ReadTags(string path, bool isMp3, AudioProbe probe, string originalFileName, DateTime modifiedAt)
  {
    using var file = TagLib.File.Create(path);
    var tags = file.RecordTags(isMp3 ? null : probe);
    var isDateParsed = DateTime.TryParseExact(originalFileName.Split('-').FirstOrDefault(), "yyMMdd", CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsedDate);
    return new RecordMetaData
    {
      Title = tags.Title,
      Artist = tags.Artist,
      Album = tags.Album,
      Genre = tags.Genre,
      Language = tags.Language,
      TrackNumber = tags.TrackNumber,
      Date = isDateParsed ? parsedDate.ToUniversalTime().AddTrack(tags.TrackNumber) : modifiedAt.ToUniversalTime(),
      Cover = await SaveCover(file.Tag.Pictures.FirstOrDefault()?.Data.Data).ConfigureAwait(false),
    };
  }

  private async Task<RecordMetaData> FromTags(UploadTags tags) => new()
  {
    Title = tags.Title?.Trim(),
    Artist = tags.Artist?.Trim(),
    Album = tags.Album?.Trim(),
    Genre = tags.Genre?.Trim(),
    Language = tags.Language,
    TrackNumber = tags.TrackNumber,
    Date = tags.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime().AddTrack(tags.TrackNumber),
    Cover = await SaveCover(tags.Cover).ConfigureAwait(false) ?? (tags.CoverId is { } id ? coverRepository.Get([id]).FirstOrDefault()?.FileName : null),
  };

  private async Task<string?> SaveCover(byte[]? cover)
  {
    if (cover == null)
    {
      return null;
    }

    var fileName = cover.ToFileName();
    await coverLoader.Save(cover, fileName).ConfigureAwait(false);
    return fileName;
  }

  private int Bitrate(string? genre) =>
    genresRepository.Bitrate(genre)
      ?? (int.TryParse(settingsRepository.Get(Compression.SettingKey, string.Empty), out var rate) && rate > 0 ? rate : Compression.DefaultBitrate);

  private static bool IsLossless(AudioProbe probe) => losslessCodecs.Contains(probe.Codec) || probe.Codec.StartsWith("pcm_", StringComparison.Ordinal);

  private static void RemoveTags(string path)
  {
    using var file = TagLib.File.Create(path);
    file.RemoveTags(TagLib.TagTypes.AllTags);
    file.Save();
  }

  /// <summary>
  /// Removes temporary file from system
  /// </summary>
  /// <param name="filePath">File to be deleted.</param>
  private static void DeleteFile(string filePath)
  {
    if (File.Exists(filePath))
    {
      File.Delete(filePath);
    }
  }
}
