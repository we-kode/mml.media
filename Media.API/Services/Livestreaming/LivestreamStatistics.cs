using Media.API.Services.Evaluation;
using Media.Application.Constants;
using Media.Application.Models.Evaluation;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Collects the anonymous counters of livestreams until the statistics worker stores them: once per minute the started and online minutes,
/// the listening clients and the different clients of the hour and of the day, per livestream and of all livestreams. Clients are kept as keyed hashes only in memory; each day has
/// its own key, which is never stored and dropped with the day.
/// </summary>
public class LivestreamStatistics
{
  private readonly Lock sync = new();
  private readonly Dictionary<(DateTime, Guid), LivestreamHourCounts> hours = [];
  private readonly Dictionary<(DateTime, Guid), HashSet<string>> hourClients = [];
  private readonly Dictionary<DateOnly, (byte[] Key, Dictionary<Guid, HashSet<string>> Clients)> days = [];
  private readonly Dictionary<(DateOnly, Guid), int> changedDays = [];
  private DateTime sampled = DateTime.MinValue;

  /// <summary>
  /// The different clients, which listened to any livestream, per hour and day.
  /// </summary>
  public ListenerCounter Listeners { get; } = new();

  /// <summary>
  /// Samples the states, listeners and listening clients of all livestreams once per minute. Further calls in the same minute are ignored.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  /// <param name="statuses">The current states of all livestreams.</param>
  /// <param name="clients">The ids of the listening clients per livestream.</param>
  public void Sample(DateTime nowUtc, IReadOnlyDictionary<Guid, LivestreamStatus> statuses, IReadOnlyDictionary<Guid, IReadOnlyCollection<string>> clients)
  {
    var minute = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, nowUtc.Minute, 0, DateTimeKind.Utc);
    var hour = minute.AddMinutes(-minute.Minute);
    var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(minute, TimeZoneInfo.Local));
    lock (sync)
    {
      if (minute <= sampled)
      {
        return;
      }

      sampled = minute;
      foreach (var (id, status) in statuses.Where(s => s.Value.State != LivestreamState.Stopped))
      {
        var row = Get(hour, id);
        row.EnabledMinutes++;
        if (status.State is LivestreamState.Online or LivestreamState.Standby)
        {
          row.OnlineMinutes++;
          row.ListenerMinutes += status.Listeners;
          row.FallbackMinutes += status.FallbackListeners;
          row.PeakListeners = Math.Max(row.PeakListeners, status.Listeners);
        }
      }

      if (!days.TryGetValue(day, out var dayClients))
      {
        dayClients = (RandomNumberGenerator.GetBytes(32), []);
        days[day] = dayClients;
      }

      foreach (var (id, ids) in clients.Where(c => c.Value.Count > 0))
      {
        var hashes = ids.Select(client => Convert.ToBase64String(HMACSHA256.HashData(dayClients.Key, Encoding.UTF8.GetBytes(client)))).ToList();
        var ofHour = Get(hourClients, (hour, id));
        ofHour.UnionWith(hashes);
        Get(hour, id).Clients = ofHour.Count;
        var ofDay = dayClients.Clients.TryGetValue(id, out var set) ? set : dayClients.Clients[id] = [];
        ofDay.UnionWith(hashes);
        changedDays[(day, id)] = ofDay.Count;
        foreach (var client in ids)
        {
          Listeners.Add(client, minute);
        }
      }

      Forget(minute);
    }
  }

  /// <summary>
  /// Returns and forgets the collected counters. The different clients are kept to count them further.
  /// </summary>
  /// <returns>The counters per hour and livestream and the different clients per day and livestream.</returns>
  public (IList<LivestreamHourCounts> Hours, IList<LivestreamDayClients> Days) Take()
  {
    lock (sync)
    {
      var rows = hours.Values.ToList();
      var dayRows = changedDays.Select(d => new LivestreamDayClients(d.Key.Item1, d.Key.Item2, d.Value)).ToList();
      hours.Clear();
      changedDays.Clear();
      return (rows, dayRows);
    }
  }

  /// <summary>
  /// Collects counters again, which could not be stored.
  /// </summary>
  /// <param name="rows">The counters returned by <see cref="Take"/>.</param>
  public void Return((IList<LivestreamHourCounts> Hours, IList<LivestreamDayClients> Days) rows)
  {
    lock (sync)
    {
      foreach (var row in rows.Hours)
      {
        Get(row.HourUtc, row.LivestreamId).Add(row);
      }

      foreach (var row in rows.Days)
      {
        changedDays[(row.Day, row.LivestreamId)] = Math.Max(changedDays.GetValueOrDefault((row.Day, row.LivestreamId)), row.Clients);
      }
    }
  }

  private void Forget(DateTime nowUtc)
  {
    var oldest = nowUtc.AddHours(-StatisticsLimits.ListenerKeepHours);
    foreach (var key in hourClients.Keys.Where(k => k.Item1 < oldest).ToList())
    {
      hourClients.Remove(key);
    }

    var oldestDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(oldest, TimeZoneInfo.Local));
    foreach (var day in days.Keys.Where(d => d < oldestDay).ToList())
    {
      days.Remove(day);
    }
  }

  private LivestreamHourCounts Get(DateTime hourUtc, Guid id)
  {
    if (!hours.TryGetValue((hourUtc, id), out var row))
    {
      row = new LivestreamHourCounts(hourUtc, id);
      hours[(hourUtc, id)] = row;
    }

    return row;
  }

  private static HashSet<string> Get(Dictionary<(DateTime, Guid), HashSet<string>> sets, (DateTime, Guid) key)
  {
    if (!sets.TryGetValue(key, out var set))
    {
      set = [];
      sets[key] = set;
    }

    return set;
  }
}
