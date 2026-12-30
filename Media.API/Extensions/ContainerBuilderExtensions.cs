using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Services;
using Media.API.Services.Ai;
using Media.API.Services.Backup;
using Media.API.Services.Federation;
using Media.API.Services.Recordings;
using Media.API.Services.Sharing;
using Media.Application.Models.Backup;
using Media.Application.Models.Federation;
using Media.Application.Models.Sharing;
using Media.Infrastructure.IO;
using Media.Infrastructure.Repositories;
using Media.Infrastructure.Repositories.Ai;
using Media.Infrastructure.Repositories.Backup;
using Media.Infrastructure.Repositories.ClientAccess;
using Media.Infrastructure.Repositories.Evaluation;
using Media.Infrastructure.Repositories.Federation;
using Media.Infrastructure.Repositories.Library;
using Media.Infrastructure.Repositories.Livestreaming;
using Media.Infrastructure.Repositories.Messaging;
using Media.Infrastructure.Repositories.Recordings;
using Media.Infrastructure.Repositories.Sharing;
using Media.Infrastructure.Services.Ai;
using Media.Infrastructure.Services.Backup;
using Media.Infrastructure.Services.Federation;
using Media.Infrastructure.Services.Library;
using Media.Infrastructure.Services.Recordings;
using Messages.Events;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using Rebus.Config;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Threading.RateLimiting;

namespace Media.API.Extensions;

/// <summary>
/// Registers the services in the container, grouped by module.
/// </summary>
public static class ContainerBuilderExtensions
{
  /// <summary>
  /// Registers the services of the settings, livestreams, announcements and statistics.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  public static void RegisterShared(this ContainerBuilder builder)
  {
    builder.RegisterType<SqlSettingsRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlLivestreamRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlNotificationRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlStatisticsRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlStatisticsEvaluationRepository>().AsImplementedInterfaces();
  }

  /// <summary>
  /// Registers the services of the albums, artists, genres, languages and covers.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  public static void RegisterLibrary(this ContainerBuilder builder)
  {
    builder.RegisterType<SqlAlbumRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlArtistRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlGenreRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlLibraryRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlCoverRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlLanguageRepository>().AsImplementedInterfaces();
    builder.RegisterType<LibraryService>().AsImplementedInterfaces();
    builder.RegisterType<CoverService>().AsImplementedInterfaces();
    builder.RegisterType<CoverLoader>().AsImplementedInterfaces().SingleInstance();
  }

  /// <summary>
  /// Registers the services of the records, their upload and playback.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  public static void RegisterRecordings(this ContainerBuilder builder)
  {
    builder.RegisterType<SqlRecordsRepository>().AsImplementedInterfaces();
    builder.RegisterType<RecordService>().AsImplementedInterfaces();
    builder.RegisterType<RecordQueryService>().AsImplementedInterfaces();
    builder.RegisterType<RecordValidator>().AsImplementedInterfaces();
    builder.RegisterType<RecordChangeService>().AsImplementedInterfaces();
    builder.RegisterType<IndexService>().AsImplementedInterfaces();
    builder.RegisterType<UploadService>().AsImplementedInterfaces();
    builder.RegisterType<Mp3Inspector>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<AudioPeaks>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<AudioConverter>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<RecordPeaksService>().AsImplementedInterfaces();
  }

  /// <summary>
  /// Registers the services of the groups, favorites and settings of clients.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  public static void RegisterClientAccess(this ContainerBuilder builder)
  {
    builder.RegisterType<SqlGroupRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFavoriteRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlClientSettingsRepository>().AsImplementedInterfaces();
  }

  /// <summary>
  /// Registers the services of the share links and rules.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  /// <param name="configuration">The configuration of the application.</param>
  public static void RegisterSharing(this ContainerBuilder builder, IConfiguration configuration)
  {
    builder.RegisterType<SqlShareRuleRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlShareQueryRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlShareLinkRepository>().AsImplementedInterfaces();
    builder.RegisterInstance((configuration.GetSection(ShareOptions.Section).Get<ShareOptions>() ?? new ShareOptions()).LoadShareStyling());
    builder.RegisterType<SharePages>().SingleInstance();
    builder.RegisterType<ShareService>();
    builder.RegisterType<ShareListening>();
    builder.RegisterType<ShareLinkRevoker>().AsImplementedInterfaces();
    builder.RegisterType<ShareArchiveService>().AsImplementedInterfaces();
  }

  /// <summary>
  /// Registers the services of the AI processing of records.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  public static void RegisterAi(this ContainerBuilder builder)
  {
    builder.RegisterType<SqlAiRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlTranscriptRepository>().AsImplementedInterfaces();
    builder.RegisterType<PgVectorStore>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<AiSettingsService>().AsSelf().AsImplementedInterfaces();
    builder.RegisterType<AiConnectionTester>();
    builder.RegisterType<AiSuggestionService>();
    builder.RegisterType<AiJobService>();
    builder.RegisterType<AiJobScheduler>().AsImplementedInterfaces();
    builder.RegisterType<AiProcessor>().AsImplementedInterfaces();
    builder.RegisterType<AiPriority>().AsSelf().SingleInstance();
    builder.RegisterType<AiSuggester>().AsImplementedInterfaces();
    builder.RegisterType<SemanticSearch>().AsImplementedInterfaces();
    builder.RegisterType<TranscriptService>().AsImplementedInterfaces();
    builder.RegisterType<AudioSegmenter>().AsImplementedInterfaces().SingleInstance();
  }

  /// <summary>
  /// Registers the services of the backup of records.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  /// <param name="configuration">The configuration of the application.</param>
  public static void RegisterBackup(this ContainerBuilder builder, IConfiguration configuration)
  {
    builder.RegisterInstance(configuration.GetSection(BackupOptions.Section).Get<BackupOptions>() ?? new BackupOptions());
    builder.RegisterType<BackupFolder>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<SqlBackupRepository>().AsImplementedInterfaces();
    builder.RegisterType<BackupService>().AsImplementedInterfaces();
    builder.RegisterType<BackupStatusService>();
    builder.RegisterType<StorageService>();
    builder.RegisterType<BackupProcessor>().AsImplementedInterfaces();
    builder.RegisterType<RecordBackupService>().AsImplementedInterfaces();
  }

  /// <summary>
  /// Registers the services of the synchronization with partner instances.
  /// </summary>
  /// <param name="builder">The builder of the container.</param>
  /// <param name="options">The options of the federation.</param>
  public static void RegisterFederation(this ContainerBuilder builder, FederationOptions options)
  {
    builder.RegisterInstance(options);
    builder.RegisterType<FederationKeyStore>().UsingConstructor(typeof(FederationOptions)).AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<FederationAssertionService>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<FederationUploadStore>().AsImplementedInterfaces().SingleInstance();
    builder.RegisterType<SqlFederationPeerRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFederationAuditRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFederationJobRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFederationInvitationRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFederationRuleRepository>().AsImplementedInterfaces();
    builder.RegisterType<SqlFederationLinkRepository>().AsImplementedInterfaces();
    builder.RegisterType<FederationNotifier>().AsImplementedInterfaces();
    builder.RegisterType<FederationAuditLogger>().AsImplementedInterfaces();
    builder.RegisterType<FederationService>().AsImplementedInterfaces();
    builder.RegisterType<FederationTrustService>().AsImplementedInterfaces();
    builder.RegisterType<FederationSyncService>().AsImplementedInterfaces();
    builder.RegisterType<FederationRecordSender>().AsImplementedInterfaces();
    builder.RegisterType<FederationRecordReceiver>().AsImplementedInterfaces();
    builder.RegisterType<RecordSyncService>().AsImplementedInterfaces();
    builder.RegisterType<FederationJobProcessor>().AsImplementedInterfaces();
  }
}
