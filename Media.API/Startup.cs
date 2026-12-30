using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Authentication;
using Media.API.Extensions;
using Media.API.Filters;
using Media.API.HostedServices;
using Media.API.Middleware;
using Media.API.Services;
using Media.API.Services.Ai;
using Media.API.Services.Backup;
using Media.API.Services.ClientAccess;
using Media.API.Services.Evaluation;
using Media.API.Services.Federation;
using Media.API.Services.Recordings;
using Media.API.Services.Sharing;
using Media.API.Sockets;
using Media.Application.Constants;
using Media.Application.Consumers;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Backup;
using Media.Application.Models.Federation;
using Media.Application.Models.Livestreaming;
using Media.Application.Models.Sharing;
using Media.DBContext;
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
using Microsoft.AspNetCore.Http;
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
using System;
using System.IO;
using System.Net.Http;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace Media.API;

public class Startup(IConfiguration configuration)
{
  public IConfiguration Configuration { get; } = configuration;

  private readonly Uri issuer = new(configuration["OpenId:Issuer"] ?? throw new ArgumentNullException("OpenId:Issuer"));

  private static readonly TimeSpan InfrastructureTimeout = TimeSpan.FromSeconds(60);
  private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

  private readonly FederationOptions federationOptions = (configuration.GetSection("Federation").Get<FederationOptions>() ?? new FederationOptions())
    .UseIssuerAsDefault(configuration["OpenId:Issuer"]);

  private readonly LivestreamOptions livestreamOptions = configuration.GetSection(LivestreamOptions.Section).Get<LivestreamOptions>() ?? new LivestreamOptions();

  private readonly MediaMtxOptions mediaMtxOptions = configuration.GetSection(MediaMtxOptions.Section).Get<MediaMtxOptions>() ?? new MediaMtxOptions();

  // This method gets called by the runtime. Use this method to add services to the container.
  public void ConfigureServices(IServiceCollection services)
  {
    Console.WriteLine($"Starting up instance '{Env.INSTANCE}'");

    services.AddTrustedForwardedHeaders(Configuration);
    services.AddMemoryCache();
    ConfigureFolders();
    services.AddControllers(options => options.Filters.Add<LegacyClientCoverFilter>());
    ConfigureLocaleServices(services);
    ConfigureApiServices(services);
    ConfigureMBusServices(services);
    ConfigureCorsServices(services);
    ConfigureAuth(services);
    ConfigureRateLimits(services);
    services.AddHostedService<MigrateBitrates>();
    services.AddHostedService<MigrateCovers>();
    services.AddHostedService<CleanupCovers>();
    services.AddHostedService<MeasurePeaks>();
    services.AddHostedService<CleanupNotifications>();
    services.AddSingleton<ListenerCounter>();
    services.AddSingleton<PlayBuffer>();
    services.AddScoped<PlayReportService>();
    services.AddHostedService<StatisticsWorker>();
    services.AddOptions<ShareOptions>().Bind(Configuration.GetSection(ShareOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
    services.AddHostedService<CleanupShareLinks>();
    services.AddSingleton<ShareLinkRevocationQueue>();
    services.AddSingleton<IShareLinkRevocationQueue>(sp => sp.GetRequiredService<ShareLinkRevocationQueue>());
    services.AddHostedService(sp => sp.GetRequiredService<ShareLinkRevocationQueue>());
    ConfigureFederationServices(services);
    services.AddLivestreams(livestreamOptions, mediaMtxOptions);
    services.AddHttpClient<IAiClient, AiClient>(c =>
    {
      c.Timeout = TimeSpan.FromMinutes(30);
      c.MaxResponseContentBufferSize = 64 * 1024 * 1024;
    });
    services.AddSingleton<AiActivity>();
    services.AddSingleton<IAiJobNotifier>(provider => provider.GetRequiredService<AiActivity>());
    services.AddHostedService<AiWorker>();
    services.AddHostedService<BackupWorker>();
  }

  private void ConfigureFederationServices(IServiceCollection services)
  {
    if (!federationOptions.IsEnabled)
    {
      Console.WriteLine("Federation is disabled, because neither 'Federation:PublicUrl' nor 'OpenId:Issuer' is configured.");
    }

    federationOptions.EnsureValidInstance(Env.INSTANCE);

    services.AddSignalR();
    services
      .AddHttpClient<IFederationClient, FederationClient>(c =>
      {
        c.Timeout = TimeSpan.FromMinutes(30);
        c.MaxResponseContentBufferSize = 1024 * 1024;
      })
      .ConfigurePrimaryHttpMessageHandler(_ => FederationHttpHandler.Create(
        federationOptions,
        acceptAnyCertificate: Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development"));
    services.AddHostedService<FederationWorker>();
  }

  private static void ConfigureFolders()
  {
    var folders = new[] { "covers" };
    foreach (var folder in folders)
    {
      var path = Path.Combine("/records", folder);
      if (!Directory.Exists(path))
      {
        Directory.CreateDirectory(path);
      }
    }
  }

  private static void ConfigureLocaleServices(IServiceCollection services)
  {
    services.AddMvc().AddDataAnnotationsLocalization(options =>
    {
      options.DataAnnotationLocalizerProvider = (type, factory) =>
          factory.Create(typeof(Resources.ValidationMessages));
    });
  }

  internal static void ConfigureApiServices(IServiceCollection services)
  {
    services.AddApiVersioning(config =>
    {
      config.ApiVersionReader = new UrlSegmentApiVersionReader();
    }).AddMvc().AddApiExplorer(options =>
    {
      options.GroupNameFormat = "'v'VV";
      options.SubstituteApiVersionInUrl = true;
      options.SubstitutionFormat = "VV";
    });
    services.AddEndpointsApiExplorer();
    if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
    {
      // configuring Swagger/OpenAPI. More at https://aka.ms/aspnetcore/swashbuckle
      services.AddSwaggerGen(config =>
      {
        config.EnableAnnotations();
        config.CustomSchemaIds(type => type.FullName!.Replace('+', '.'));
      });
      services.AddOptions<SwaggerGenOptions>().Configure<IApiVersionDescriptionProvider>((config, provider) =>
      {
        foreach (var description in provider.ApiVersionDescriptions)
        {
          config.SwaggerDoc(description.GroupName, new OpenApiInfo { Title = "Media Api", Version = description.GroupName });
        }
      });
    }
  }

  private void ConfigureMBusServices(IServiceCollection services)
  {
    // Configure Rebus with RabbitMQ transport
    var mBusConnection = Configuration.GetMessageBusConnectionString();

    services.AddRebus(mt =>
      mt.Transport(t => t.UseRabbitMq(mBusConnection, "mml.media.queue")),
      onCreated: bus => RetryTransient("Message bus", async () =>
      {
        // Hier werden alle Abonnements beim Start einmalig registriert
        await bus.Subscribe<GroupCreated>();
        await bus.Subscribe<GroupDeleted>();
        await bus.Subscribe<GroupUpdated>();
        await bus.Subscribe<ClientStateUpdated>();
        await bus.Subscribe<AdminPermissionsChanged>();
      }, InfrastructureTimeout)
    );

    services.AutoRegisterHandlersFromAssemblyOf<GroupConsumer>();
    services.AutoRegisterHandlersFromAssemblyOf<AuthorizationClient>();
  }

  private static void ConfigureCorsServices(IServiceCollection services)
  {
    services.AddCors(options =>
    {
      options.AddDefaultPolicy(builder =>
      {
        builder.AllowAnyOrigin()
                 .AllowAnyMethod()
                 .AllowAnyHeader();
      });
    });
  }

  /// <summary>
  /// Configures the rate limits, which protect the server from clients sending too many requests.
  /// </summary>
  /// <param name="services">Services of the application.</param>
  internal static void ConfigureRateLimits(IServiceCollection services)
  {
    static string Partition(HttpContext context) => context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;

    services.AddRateLimiter(options =>
    {
      options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
      options.OnRejected = (context, _) =>
      {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
          context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }

        return ValueTask.CompletedTask;
      };
      foreach (var (name, (permits, window)) in RateLimits.Policies)
      {
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(Partition(context), _ => new FixedWindowRateLimiterOptions
        {
          PermitLimit = permits,
          Window = window,
        }));
      }
    });
  }

  internal void ConfigureAuth(IServiceCollection services)
  {
    services.AddHttpClient<IAuthorizationClient, AuthorizationClient>(c =>
    {
      c.BaseAddress = issuer!;
    })
    .ConfigureHttpClient(c =>
    {
      c.DefaultRequestHeaders.Add("ClientId", Configuration["ApiClient:ClientId"]);
      c.DefaultRequestHeaders.Add("ClientSecret", Configuration["ApiClient:ClientSecret"]);
    });

    services.AddAuthentication(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
      .AddScheme<AuthenticationSchemeOptions, FederationPeerAuthenticationHandler>(FederationPeerAuthenticationHandler.SchemeName, null);

    services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Media.API.Authorization.PermissionHandler>();
    services.AddAuthorizationBuilder()
      .AddPolicy(Roles.Admin, policy =>
      {
        policy.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(OpenIddictConstants.Claims.Role, Roles.Admin);
      })
      .AddPolicy(Roles.Client, policy =>
      {
        policy.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(OpenIddictConstants.Claims.Role, Roles.Client);
      });

    services.AddOpenIddict()
    .AddValidation(options =>
    {
      options.SetIssuer(issuer);
      options.AddAudiences($"wekode.mml.media/{Env.INSTANCE.ToLower()}");
      options.UseSystemNetHttp()
        .ConfigureHttpClient(c =>
        {
          c.DefaultRequestHeaders.Add("ClientId", Configuration["ApiClient:ClientId"]);
          c.DefaultRequestHeaders.Add("ClientSecret", Configuration["ApiClient:ClientSecret"]);
        })
        .ConfigureHttpClientHandler(handler =>
        {
          if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
          {
            handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
          }
        });
      options.UseAspNetCore();
    });
  }

  // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
  public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
  {
    app.UseLivestreamInternalPorts(mediaMtxOptions);
    app.UseForwardedHeaders();
    app.UseLivestreamIngest();
    app.UseTransientFailureHandling();
    app.UseApiKeyValidation();
    // Configure the HTTP request pipeline.
    if (env.IsDevelopment())
    {
      app.UseSwagger();
      app.UseSwaggerUI(config =>
      {
        foreach (var description in app.ApplicationServices.GetRequiredService<IApiVersionDescriptionProvider>().ApiVersionDescriptions)
        {
          config.SwaggerEndpoint($"/swagger/{description.GroupName}/swagger.json", $"Media API {description.GroupName}");
        }
      });
      app.UseDeveloperExceptionPage();
    }
    var supportedCultures = new[] { "en", "en_US", "de", "de_DE", "ru", "ru_RU" };
    var localizationOptions = new RequestLocalizationOptions()
        .SetDefaultCulture(supportedCultures[0])
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);

    app.UseRequestLocalization(localizationOptions);
    if (Program.UseTls(Configuration))
    {
      app.UseHttpsRedirection();
    }
    app.UseRouting();
    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();

    app.UseEndpoints(endpoints =>
    {
      endpoints.MapControllers();
      endpoints.MapHub<FederationHub>("/hub/federation");
      endpoints.MapHub<LivestreamHub>("/hub/livestream", options => options.CloseOnAuthenticationExpiration = true);
    });
  }

  /// <summary>
  /// Configures the autofac dependency injections for this project.
  /// </summary>
  /// <param name="cBuilder"><see cref="ContainerBuilder"/></param>
  public void ConfigureContainer(ContainerBuilder cBuilder)
  {
    // db context
    ApplicationDBContext factory()
    {
      var optionsBuilder = new DbContextOptionsBuilder<ApplicationDBContext>();
      optionsBuilder.UseNpgsql(Configuration.GetConnectionString("MediaConnection"), o => o.ExecutionStrategy(d => new TransactionAwareRetryingExecutionStrategy(d, 3, TimeSpan.FromSeconds(5), null)));

      return new ApplicationDBContext(optionsBuilder.Options);
    }

    cBuilder.RegisterInstance(factory);
    MigrateDB(factory);

    cBuilder.RegisterType<SqlAlbumRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlArtistRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlGenreRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlLibraryRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlCoverRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlLanguageRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlSettingsRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlRecordsRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlGroupRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlLivestreamRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlNotificationRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlShareRuleRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlShareQueryRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlShareLinkRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFavoriteRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlClientSettingsRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlStatisticsRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlStatisticsEvaluationRepository>().AsImplementedInterfaces();
    cBuilder.RegisterInstance((Configuration.GetSection(ShareOptions.Section).Get<ShareOptions>() ?? new ShareOptions()).LoadShareStyling());
    cBuilder.RegisterType<SharePages>().SingleInstance();
    cBuilder.RegisterType<ShareService>();
    cBuilder.RegisterType<ShareListening>();
    cBuilder.RegisterType<ShareLinkRevoker>().AsImplementedInterfaces();
    cBuilder.RegisterType<ShareArchiveService>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordService>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordQueryService>().AsImplementedInterfaces();
    cBuilder.RegisterType<LibraryService>().AsImplementedInterfaces();
    cBuilder.RegisterType<CoverService>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordValidator>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordChangeService>().AsImplementedInterfaces();
    cBuilder.RegisterType<IndexService>().AsImplementedInterfaces();
    cBuilder.RegisterType<UploadService>().AsImplementedInterfaces();
    cBuilder.RegisterType<CoverLoader>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<Mp3Inspector>().AsImplementedInterfaces().SingleInstance();

    // ai
    cBuilder.RegisterType<SqlAiRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlTranscriptRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<PgVectorStore>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<AiSettingsService>().AsSelf().AsImplementedInterfaces();
    cBuilder.RegisterType<AiSuggestionService>();
    cBuilder.RegisterType<AiJobService>();
    cBuilder.RegisterType<AiJobScheduler>().AsImplementedInterfaces();
    cBuilder.RegisterType<AiProcessor>().AsImplementedInterfaces();
    cBuilder.RegisterType<AiPriority>().AsSelf().SingleInstance();
    cBuilder.RegisterType<AiSuggester>().AsImplementedInterfaces();
    cBuilder.RegisterType<SemanticSearch>().AsImplementedInterfaces();
    cBuilder.RegisterType<TranscriptService>().AsImplementedInterfaces();
    cBuilder.RegisterType<AudioSegmenter>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<AudioPeaks>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<AudioConverter>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<RecordPeaksService>().AsImplementedInterfaces();

    // backup
    cBuilder.RegisterInstance(Configuration.GetSection(BackupOptions.Section).Get<BackupOptions>() ?? new BackupOptions());
    cBuilder.RegisterType<BackupFolder>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<SqlBackupRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<BackupService>().AsImplementedInterfaces();
    cBuilder.RegisterType<BackupStatusService>();
    cBuilder.RegisterType<StorageService>();
    cBuilder.RegisterType<BackupProcessor>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordBackupService>().AsImplementedInterfaces();

    // federation
    cBuilder.RegisterInstance(federationOptions);
    cBuilder.RegisterType<FederationKeyStore>().UsingConstructor(typeof(FederationOptions)).AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<FederationAssertionService>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<FederationUploadStore>().AsImplementedInterfaces().SingleInstance();
    cBuilder.RegisterType<SqlFederationPeerRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFederationAuditRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFederationJobRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFederationInvitationRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFederationRuleRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlFederationLinkRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<FederationNotifier>().AsImplementedInterfaces();
    cBuilder.RegisterType<FederationAuditLogger>().AsImplementedInterfaces();
    cBuilder.RegisterType<FederationService>().AsImplementedInterfaces();
    cBuilder.RegisterType<FederationSyncService>().AsImplementedInterfaces();
    cBuilder.RegisterType<RecordSyncService>().AsImplementedInterfaces();
    cBuilder.RegisterType<FederationJobProcessor>().AsImplementedInterfaces();
  }

  private static void MigrateDB(Func<ApplicationDBContext> factory)
  {
    RetryTransient("Database", () =>
    {
      using var context = factory();
      if (context.Database.IsRelational())
      {
        context.Database.Migrate();
      }

      InstanceNameGuard.Ensure(new SqlSettingsRepository(factory), Env.INSTANCE);
      return Task.CompletedTask;
    }, InfrastructureTimeout).GetAwaiter().GetResult();
  }

  internal static async Task RetryTransient(string service, Func<Task> action, TimeSpan timeout)
  {
    var deadline = DateTime.UtcNow + timeout;
    var delay = TimeSpan.FromSeconds(1);
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        await action();
        return;
      }
      catch (Exception e) when (TransientFailureHandler.IsTransient(e) && DateTime.UtcNow + delay < deadline)
      {
        Console.WriteLine($"{service} is not available (attempt {attempt}): {e.GetType().Name}: {e.Message}. Retrying in {delay.TotalSeconds} s.");
        await Task.Delay(delay);
        delay = delay * 2 < MaxRetryDelay ? delay * 2 : MaxRetryDelay;
      }
    }
  }
}
