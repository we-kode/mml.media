using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Extensions;
using Media.API.Filters;
using Media.API.HostedServices;
using Media.API.Middleware;
using Media.API.Services.Ai;
using Media.API.Services.Evaluation;
using Media.API.Services.Sharing;
using Media.API.Sockets;
using Media.Application.Constants;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.Application.Models.Livestreaming;
using Media.Application.Models.Sharing;
using Media.DBContext;
using Media.Infrastructure.Services.Ai;
using Media.Infrastructure.Services.Federation;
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
using System;
using System.IO;
using System.Threading.RateLimiting;

namespace Media.API;

public class Startup(IConfiguration configuration)
{
  public IConfiguration Configuration { get; } = configuration;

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
    services.AddValidationMessages().AddVersionedApi().AddMessageBus(Configuration).AddOpenCors().AddAuth(Configuration).AddRateLimits();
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
    InfrastructureStartup.Migrate(factory);

    cBuilder.RegisterShared();
    cBuilder.RegisterLibrary();
    cBuilder.RegisterRecordings();
    cBuilder.RegisterClientAccess();
    cBuilder.RegisterSharing(Configuration);
    cBuilder.RegisterAi();
    cBuilder.RegisterBackup(Configuration);
    cBuilder.RegisterFederation(federationOptions);
  }
}
