using Media.Infrastructure.Exceptions;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.Globalization;
using System.Net.Http;
using System.Threading;

namespace Media.API.Services.Ai;

/// <summary>
/// Errors of the AI APIs, which are shown to admins.
/// </summary>
public static class AiRequestErrors
{
  /// <summary>
  /// Returns whether the exception is an error of an AI API, whose message may be shown.
  /// </summary>
  /// <param name="exception">The exception.</param>
  public static bool IsRequestError(Exception exception) => exception is AiRequestException or HttpRequestException or OperationCanceledException;

  /// <summary>
  /// Returns the message shown for an error of an AI API.
  /// </summary>
  /// <param name="exception">The exception.</param>
  public static string ErrorMessage(Exception exception) => exception is OperationCanceledException ? "Timeout" : exception.Message;
}
