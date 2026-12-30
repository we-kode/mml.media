using Media.Application.Constants;
using Media.Application.Models.Evaluation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Media.API.Services.Evaluation;

/// <summary>
/// Counts the different clients, which played a record or listened to a livestream in an hour and on a day, without keeping their ids.
/// Clients are stored as keyed hashes only in memory; each day has its own key, which is never stored and dropped with the day.
/// </summary>
public class ListenerCounter
{
  private readonly Lock sync = new();
  private readonly Dictionary<DateTime, HashSet<string>> hours = [];
  private readonly Dictionary<DateOnly, (byte[] Key, HashSet<string> Listeners)> days = [];
  private readonly HashSet<(DateTime Hour, DateOnly Day)> changed = [];

  /// <summary>
  /// Counts the client as listener of the hour and day of the time.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="startedAtUtc">Start of the play or time of the livestream sample in UTC.</param>
  public void Add(string clientId, DateTime startedAtUtc)
  {
    var hour = new DateTime(startedAtUtc.Year, startedAtUtc.Month, startedAtUtc.Day, startedAtUtc.Hour, 0, 0, DateTimeKind.Utc);
    var day = LocalDay(startedAtUtc);
    lock (sync)
    {
      if (!days.TryGetValue(day, out var listeners))
      {
        listeners = (RandomNumberGenerator.GetBytes(32), []);
        days[day] = listeners;
      }

      var hash = Convert.ToBase64String(HMACSHA256.HashData(listeners.Key, Encoding.UTF8.GetBytes(clientId)));
      if (!hours.TryGetValue(hour, out var hourListeners))
      {
        hourListeners = [];
        hours[hour] = hourListeners;
      }

      var added = hourListeners.Add(hash);
      added |= listeners.Listeners.Add(hash);
      if (added)
      {
        changed.Add((hour, day));
      }
    }
  }

  /// <summary>
  /// Returns the counts of the hours and days with new listeners since the last call and forgets hours and days older than
  /// <see cref="StatisticsLimits.ListenerKeepHours"/>.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  public IList<ListenerCount> Counts(DateTime nowUtc)
  {
    lock (sync)
    {
      var counts = changed
        .OrderBy(c => c.Hour)
        .Select(c => new ListenerCount(c.Hour, hours[c.Hour].Count, c.Day, days[c.Day].Listeners.Count))
        .ToList();
      changed.Clear();

      var oldest = nowUtc.AddHours(-StatisticsLimits.ListenerKeepHours);
      foreach (var hour in hours.Keys.Where(h => h < oldest).ToList())
      {
        hours.Remove(hour);
      }

      var oldestDay = LocalDay(oldest);
      foreach (var day in days.Keys.Where(d => d < oldestDay).ToList())
      {
        days.Remove(day);
      }

      return counts;
    }
  }

  /// <summary>
  /// Returns the counts, which could not be written, with the next call of <see cref="Counts"/>, as long as their hours are kept.
  /// </summary>
  /// <param name="counts">The counts returned by <see cref="Counts"/>.</param>
  public void Retry(IEnumerable<ListenerCount> counts)
  {
    lock (sync)
    {
      foreach (var count in counts.Where(c => hours.ContainsKey(c.HourUtc) && days.ContainsKey(c.Day)))
      {
        changed.Add((count.HourUtc, count.Day));
      }
    }
  }

  private static DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local));
}
