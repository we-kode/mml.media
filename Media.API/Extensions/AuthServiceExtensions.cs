using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Authentication;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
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
using System.Net.Http;
using System.Threading.RateLimiting;

namespace Media.API.Extensions;

/// <summary>
/// Registers the authentication of admins, clients and partner instances and the permissions.
/// </summary>
public static class AuthServiceExtensions
{
  /// <summary>
  /// Registers the validation of the access tokens with the identity service, the authentication of partner instances and the policies.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  /// <param name="configuration">The configuration of the application.</param>
  public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration configuration)
  {
    var issuer = new Uri(configuration["OpenId:Issuer"] ?? throw new ArgumentNullException("OpenId:Issuer"));
    services.AddHttpClient<IAuthorizationClient, AuthorizationClient>(c =>
    {
      c.BaseAddress = issuer;
    })
    .ConfigureHttpClient(c =>
    {
      c.DefaultRequestHeaders.Add("ClientId", configuration["ApiClient:ClientId"]);
      c.DefaultRequestHeaders.Add("ClientSecret", configuration["ApiClient:ClientSecret"]);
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
          c.DefaultRequestHeaders.Add("ClientId", configuration["ApiClient:ClientId"]);
          c.DefaultRequestHeaders.Add("ClientSecret", configuration["ApiClient:ClientSecret"]);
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
    return services;
  }
}
