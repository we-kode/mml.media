using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Consumers;
using Media.Infrastructure.Repositories.ClientAccess;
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
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace Media.API.Extensions;

/// <summary>
/// Registers what all endpoints share: versions, texts, message bus, CORS and rate limits.
/// </summary>
public static class ApiServiceExtensions
{
  /// <summary>
  /// Registers the texts of invalid requests in the languages of the apps.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  public static IServiceCollection AddValidationMessages(this IServiceCollection services)
  {
    services.AddMvc().AddDataAnnotationsLocalization(options =>
    {
      options.DataAnnotationLocalizerProvider = (type, factory) =>
          factory.Create(typeof(Resources.ValidationMessages));
    });
    return services;
  }

  /// <summary>
  /// Registers the versions of the API and in development its description.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  public static IServiceCollection AddVersionedApi(this IServiceCollection services)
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
    return services;
  }

  /// <summary>
  /// Registers the message bus and subscribes to the events of the other services.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  /// <param name="configuration">The configuration of the application.</param>
  public static IServiceCollection AddMessageBus(this IServiceCollection services, IConfiguration configuration)
  {
    // Configure Rebus with RabbitMQ transport
    var mBusConnection = configuration.GetMessageBusConnectionString();

    services.AddRebus(mt =>
      mt.Transport(t => t.UseRabbitMq(mBusConnection, "mml.media.queue")),
      onCreated: bus => InfrastructureStartup.Retry("Message bus", async () =>
      {
        // all subscriptions are registered once on startup
        await bus.Subscribe<GroupCreated>();
        await bus.Subscribe<GroupDeleted>();
        await bus.Subscribe<GroupUpdated>();
        await bus.Subscribe<ClientStateUpdated>();
        await bus.Subscribe<AdminPermissionsChanged>();
      }, InfrastructureStartup.Timeout)
    );

    services.AutoRegisterHandlersFromAssemblyOf<GroupConsumer>();
    services.AutoRegisterHandlersFromAssemblyOf<AuthorizationClient>();
    return services;
  }

  /// <summary>
  /// Allows requests from all origins.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  public static IServiceCollection AddOpenCors(this IServiceCollection services)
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
    return services;
  }

  /// <summary>
  /// Registers the rate limits, which protect the server from clients sending too many requests.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  public static IServiceCollection AddRateLimits(this IServiceCollection services)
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
    return services;
  }
}
