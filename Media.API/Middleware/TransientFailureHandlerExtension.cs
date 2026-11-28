using Microsoft.AspNetCore.Builder;

namespace Media.API.Middleware;

/// <summary>
/// Registers the <see cref="TransientFailureHandler"/>.
/// </summary>
public static class TransientFailureHandlerExtension
{
  /// <summary>
  /// Answers requests, which failed because of a temporarily unavailable database or message bus, with 503 Service Unavailable.
  /// </summary>
  /// <param name="app">The application builder.</param>
  /// <returns>The application builder.</returns>
  public static IApplicationBuilder UseTransientFailureHandling(this IApplicationBuilder app)
  {
    app.UseMiddleware<TransientFailureHandler>();
    return app;
  }
}
