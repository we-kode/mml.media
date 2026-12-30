using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Media.API.Middleware;
using Media.Application.Constants;
using Media.DBContext;
using Media.Infrastructure.Repositories;
using Media.Infrastructure.Services.Federation;
using Messages.Events;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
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
/// Waits on startup for the database and the message bus, which may start later than this service.
/// </summary>
public static class InfrastructureStartup
{
  private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

  /// <summary>
  /// Time after which the startup is given up.
  /// </summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

  /// <summary>
  /// Migrates the database and ensures, that the instance was not renamed.
  /// </summary>
  /// <param name="factory">Creates the context of the database.</param>
  public static void Migrate(Func<ApplicationDBContext> factory)
  {
    Retry("Database", () =>
    {
      using var context = factory();
      if (context.Database.IsRelational())
      {
        context.Database.Migrate();
      }

      InstanceNameGuard.Ensure(new SqlSettingsRepository(factory), Env.INSTANCE);
      return Task.CompletedTask;
    }, Timeout).GetAwaiter().GetResult();
  }

  /// <summary>
  /// Repeats the action until the service is available. Other failures are not repeated.
  /// </summary>
  /// <param name="service">Name of the service shown in the log.</param>
  /// <param name="action">The action.</param>
  /// <param name="timeout">Time after which the last failure is thrown.</param>
  public static async Task Retry(string service, Func<Task> action, TimeSpan timeout)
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
