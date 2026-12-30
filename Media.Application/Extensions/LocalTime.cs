using System;

namespace Media.Application.Extensions;

/// <summary>
/// Converts times to the time zone of the server.
/// </summary>
public static class LocalTime
{
  /// <summary>
  /// Returns the day of the time in the time zone of the server.
  /// </summary>
  /// <param name="utc">The time in UTC.</param>
  public static DateOnly Day(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local));
}
