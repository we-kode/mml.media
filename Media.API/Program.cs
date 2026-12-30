using Autofac.Extensions.DependencyInjection;
using Media.Application.Models.Livestreaming;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System;
using System.Net;

namespace Media.API
{
  public class Program
  {

    public static bool IsTest()
    {
      return Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Test";
    }

    /// <summary>
    /// Determines whether the service listens on https, which is the case when a certificate is configured in <c>TLS:Cert</c>.
    /// </summary>
    public static bool UseTls(IConfiguration configuration)
    {
      return !string.IsNullOrWhiteSpace(configuration["TLS:Cert"]);
    }

    /// <summary>
    /// Returns the internal port of the authentication requests of MediaMTX.
    /// </summary>
    public static int HookPort(IConfiguration configuration)
    {
      return MediaMtx(configuration).HookPort;
    }

    private static MediaMtxOptions MediaMtx(IConfiguration configuration) =>
      configuration.GetSection(MediaMtxOptions.Section).Get<MediaMtxOptions>() ?? new MediaMtxOptions();

    public static void Main(string[] args)
    {
      CreateHostBuilder(args).Build().Run();
    }

    public static IHostBuilder CreateHostBuilder(string[] args)
    {
      var config = new ConfigurationBuilder()
        .AddJsonFile(IsTest() ? "./test.appsettings.json" : "/configs/appsettings.json")
        .Build();

      return Host.CreateDefaultBuilder(args)
          .UseServiceProviderFactory(new AutofacServiceProviderFactory())
          .ConfigureWebHostDefaults(webBuilder =>
          {
            webBuilder.UseConfiguration(config);
            webBuilder.UseStartup<Startup>();
            webBuilder.ConfigureKestrel(options =>
            {
              options.ListenAnyIP(5052, listenOptions =>
              {
                if (UseTls(config))
                {
                  listenOptions.UseHttps(config["TLS:Cert"]!, config["TLS:Password"]);
                  Console.WriteLine("'TLS:Cert' configured. Listening on https.");
                }
                else
                {
                  Console.WriteLine("No 'TLS:Cert' configured. Listening on http, TLS has to be terminated by the reverse proxy.");
                }
              });
              // internal port, on which only MediaMTX authenticates readers and publishers. The reverse proxy never forwards to it.
              options.ListenAnyIP(HookPort(config));
              // loopback port, on which ffmpeg reads HLS sources with credentials through Media
              options.Listen(IPAddress.Loopback, MediaMtx(config).HlsProxyPort);
            });
          });
    }
  }
}
