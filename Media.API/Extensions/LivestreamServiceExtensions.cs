using Media.API.HostedServices;
using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Livestreaming;
using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;

namespace Media.API.Extensions;

/// <summary>
/// Registers the livestreams: encrypted credentials of sources, MediaMTX, the publishers of Media, the listening sessions, the hub events and the internal endpoints.
/// </summary>
public static class LivestreamServiceExtensions
{
  /// <summary>
  /// Registers the services of livestreams.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  /// <param name="livestreamOptions">The options of livestreams.</param>
  /// <param name="mediaMtxOptions">The options of MediaMTX.</param>
  /// <returns>The services.</returns>
  /// <exception cref="InvalidOperationException">If the secret of the credentials can neither be read nor created.</exception>
  public static IServiceCollection AddLivestreams(this IServiceCollection services, LivestreamOptions livestreamOptions, MediaMtxOptions mediaMtxOptions)
  {
    // credentials of sources
    var keyEncryptor = new LivestreamKeyEncryptor(LivestreamKeyEncryptor.LoadSecret(SecretReader.Read(LivestreamKeyEncryptor.SecretEnv), livestreamOptions.GeneratedKeySecretPath));
    services.AddSingleton(keyEncryptor);
    services.AddDataProtection()
      .SetApplicationName("mml.media")
      .PersistKeysToFileSystem(new DirectoryInfo(livestreamOptions.KeysPath))
      .AddKeyManagementOptions(options => options.XmlEncryptor = keyEncryptor);
    services.AddSingleton<ILivestreamSecretProtector, LivestreamSecretProtector>();

    // sources
    var validator = new LivestreamSourceValidator(livestreamOptions);
    services.AddSingleton(validator);
    services.AddSingleton<ILivestreamSourceValidator>(validator);
    services.AddSingleton<IAudioDevices>(sp => new AudioDevices(sp.GetRequiredService<IMemoryCache>()));
    services
      .AddHttpClient<IChannelServerClient, ChannelServerClient>(c =>
      {
        c.Timeout = TimeSpan.FromSeconds(10);
        c.MaxResponseContentBufferSize = 256 * 1024;
      })
      .ConfigurePrimaryHttpMessageHandler(_ => ChannelServerClient.CreateHandler(validator));
    services
      .AddHttpClient<LivestreamSourceClient>(c => c.Timeout = Timeout.InfiniteTimeSpan)
      .ConfigurePrimaryHttpMessageHandler(_ => LivestreamSourceClient.CreateHandler(validator));
    services.AddSingleton<LivestreamSourceTester>();
    services.AddTransient<LivestreamSourceChanges>();

    // MediaMTX
    var credentials = new MediaMtxCredentials();
    services.AddSingleton(credentials);
    services.AddSingleton(mediaMtxOptions);
    services
      .AddHttpClient<IMediaMtxClient, MediaMtxClient>(c =>
      {
        c.BaseAddress = new Uri(mediaMtxOptions.ApiUrl.TrimEnd('/') + "/");
        c.Timeout = TimeSpan.FromSeconds(10);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
          Convert.ToBase64String(Encoding.UTF8.GetBytes($"{MediaMtxCredentials.ApiUser}:{credentials.ApiPassword}")));
      })
      .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
    services.AddTransient<IAccessTokenValidator, AccessTokenValidator>();
    services.AddSingleton<LivestreamSessions>();
    services.AddSingleton<LivestreamStatistics>();
    services.AddTransient<MediaMtxAuthorizer>();
    services.AddSingleton<LivestreamReconciler>();
    services.AddSingleton<ILivestreamReconciler>(sp => sp.GetRequiredService<LivestreamReconciler>());
    services.AddHostedService(sp => sp.GetRequiredService<LivestreamReconciler>());

    // publishers and loudness of Media
    services.AddSingleton(new LivestreamHlsProxy(mediaMtxOptions.HlsProxyPort));
    services.AddSingleton<LivestreamPublisherFactory>();
    services.AddSingleton(sp => new LivestreamLevelReader(credentials, mediaMtxOptions, sp.GetRequiredService<ILogger<LivestreamLevelReader>>()));
    services.AddSingleton<LivestreamNotifier>();
    services.AddSingleton<ILivestreamNotifier>(sp => sp.GetRequiredService<LivestreamNotifier>());
    services.AddSingleton(sp => new LiveChannelManager(
      sp.GetRequiredService<ILivestreamRepository>(),
      sp.GetRequiredService<ILivestreamReconciler>(),
      sp.GetRequiredService<LivestreamPublisherFactory>(),
      sp.GetRequiredService<ILivestreamNotifier>(),
      sp.GetRequiredService<ILoggerFactory>()));
    services.AddSingleton<ILivestreamDemand>(sp => sp.GetRequiredService<LiveChannelManager>());
    services.AddHostedService(sp => sp.GetRequiredService<LiveChannelManager>());
    services.AddTransient<LivestreamService>();
    return services;
  }

  /// <summary>
  /// Answers the internal ports of livestreams: the authentication requests of MediaMTX and the HLS sources for ffmpeg.
  /// Must be called before the forwarded headers are applied, so the real address of the requests is checked.
  /// </summary>
  /// <param name="app">The application.</param>
  /// <param name="options">The options of MediaMTX.</param>
  /// <returns>The application.</returns>
  public static IApplicationBuilder UseLivestreamInternalPorts(this IApplicationBuilder app, MediaMtxOptions options)
  {
    app.MapWhen(context => context.Connection.LocalPort == options.HookPort, hook => hook.MapWhen(
      context => HttpMethods.IsPost(context.Request.Method) && context.Request.Path == MediaMtxAuthEndpoint.Path,
      auth => auth.Run(MediaMtxAuthEndpoint.Handle)));
    app.MapWhen(context => context.Connection.LocalPort == options.HlsProxyPort,
      proxy => proxy.Run(context => context.RequestServices.GetRequiredService<LivestreamHlsProxy>().Handle(context)));
    return app;
  }

  /// <summary>
  /// Receives broadcast software, which sends like to an Icecast server with Basic authentication instead of an app key and token.
  /// Must be called after the forwarded headers are applied, so the rate limit uses the address of the sender.
  /// </summary>
  /// <param name="app">The application.</param>
  /// <returns>The application.</returns>
  public static IApplicationBuilder UseLivestreamIngest(this IApplicationBuilder app) =>
    app.MapWhen(context => context.Request.Path.StartsWithSegments(IcecastIngestEndpoint.PathPrefix.TrimEnd('/')), ingest => ingest.Run(IcecastIngestEndpoint.Handle));
}
