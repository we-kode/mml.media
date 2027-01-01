using FFmpeg.NET;
using Media.Application.Constants.Recordings;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.HostedServices;

public class MigrateBitrates(ISettingRepository settings, IGenreRepository genres, ILogger<MigrateBitrates> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    try
    {
      if (string.IsNullOrWhiteSpace(settings.Get(Compression.SettingKey, string.Empty)))
      {
        settings.Save(Compression.SettingKey, Compression.DefaultBitrate.ToString());
      }

      var isMigrated = settings.Get("MigrationBitrates", bool.FalseString);
      if (bool.Parse(isMigrated))
      {
        return;
      }

      // migrate bitrate for all existing files
      logger.LogInformation("Start migration of bitrate indexing...");
      Engine engine = new($"/usr/bin/ffmpeg");
      var path = @$"/records/";
      var files = Directory.GetFiles(path);
      for (int i = 0; i < files.Length; ++i)
      {
        var filePath = files[i];
        logger.LogInformation("Get Bitrate of {File} ({Index}/{Count})", filePath, i, files.Length);
        var file = new InputFile(filePath);
        var fileMetaData = await engine.GetMetaDataAsync(file, stoppingToken).ConfigureAwait(false);
        await genres.UpdateBitrate(file.FileInfo.Name, fileMetaData.AudioData.BitRateKbs).ConfigureAwait(false);
      }
      logger.LogInformation("Bitrates of existing files indexed.");
      settings.Save("MigrationBitrates", bool.TrueString);
    }
    catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
    {
      logger.LogError(e, "Migration of bitrates failed. The migration is repeated on the next start.");
    }
  }
}
