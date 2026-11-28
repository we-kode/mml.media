using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client.Exceptions;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Middleware;

/// <summary>
/// Answers requests, which failed because the database or the message bus is temporarily unavailable, with 503 Service Unavailable.
/// </summary>
public class TransientFailureHandler(RequestDelegate next, ILogger<TransientFailureHandler> logger)
{
  private const string RetryAfterSeconds = "5";
  private static readonly string[] TransientSqlStates = ["57P01", "57P02", "57P03"];

  /// <summary>
  /// Invokes the next middleware and converts transient infrastructure failures into a 503 response.
  /// </summary>
  /// <param name="context">The context of the request.</param>
  public async Task Invoke(HttpContext context)
  {
    try
    {
      await next(context);
    }
    catch (Exception e) when (!context.Response.HasStarted && IsTransient(e))
    {
      logger.LogWarning("Request {Path} failed, because a service is temporarily unavailable: {Type}: {Message}", context.Request.Path, e.GetType().Name, e.Message);
      context.Response.Clear();
      context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
      context.Response.Headers.RetryAfter = RetryAfterSeconds;
    }
  }

  /// <summary>
  /// Determines whether the exception or one of its inner exceptions is a temporary failure of the database or the message bus.
  /// </summary>
  /// <param name="exception">The exception to check.</param>
  /// <returns>True, if the failure is transient and the operation can be retried later.</returns>
  public static bool IsTransient(Exception? exception)
  {
    for (var e = exception; e != null; e = e.InnerException)
    {
      var isTransient = e switch
      {
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsTransient),
        PostgresException postgres => TransientSqlStates.Contains(postgres.SqlState) || postgres.SqlState.StartsWith("08", StringComparison.Ordinal),
        NpgsqlException npgsql => npgsql.IsTransient,
        TimeoutException timeout => timeout.Source?.StartsWith("Npgsql", StringComparison.Ordinal) == true,
        RetryLimitExceededException or BrokerUnreachableException or AlreadyClosedException => true,
        _ => false,
      };
      if (isTransient)
      {
        return true;
      }
    }

    return false;
  }
}
