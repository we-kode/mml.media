using System;

namespace Media.Application.Extensions;

/// <summary>
/// Orders the records of a day by their track number, which is stored as minutes of the date.
/// </summary>
public static class TrackDateExtensions
{
  private const int LastMinuteOfDay = 1439;

  /// <summary>
  /// Returns the start of a day moved by the track number. Larger track numbers stay on the last minute of the day.
  /// </summary>
  /// <param name="day">Start of the day.</param>
  /// <param name="track">The track number.</param>
  public static DateTime AddTrack(this DateTime day, int track) => day.AddMinutes(Minutes(track));

  /// <summary>
  /// Returns the date moved from one track number to another. Dates, which do not contain the track number, are not changed.
  /// </summary>
  /// <param name="date">The date.</param>
  /// <param name="track">The current track number.</param>
  /// <param name="newTrack">The new track number.</param>
  public static DateTime MoveTrack(this DateTime date, int track, int newTrack)
  {
    var day = date.AddMinutes(-Minutes(track));
    return day.ToLocalTime().TimeOfDay == TimeSpan.Zero ? day.AddTrack(newTrack) : date;
  }

  private static int Minutes(int track) => Math.Min(track, LastMinuteOfDay);
}
