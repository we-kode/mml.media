using Media.API.Contracts.Evaluation;
using Media.Application.Constants.Evaluation;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Models.Evaluation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Services.Evaluation;

/// <summary>
/// Validates the plays reported by clients, buffers them for the anonymous statistics and counts the listeners.
/// </summary>
public class PlayReportService(
  ISettingRepository settings,
  IRecordRepository records,
  PlayBuffer buffer,
  ListenerCounter listeners)
{
  /// <summary>
  /// Whether statistics are recorded.
  /// </summary>
  public bool IsEnabled() => StatisticsSettings.Enabled(settings.Get(StatisticsSettings.EnabledKey, string.Empty));

  /// <summary>
  /// Counts the client as listener of the hour and day without the played record, if statistics are recorded. Independent of the reports, which
  /// clients only send with the consent of the user.
  /// </summary>
  /// <param name="clientId">Id of the listening client.</param>
  /// <param name="nowUtc">The current time in UTC.</param>
  public void Listened(string clientId, DateTime nowUtc)
  {
    if (IsEnabled())
    {
      listeners.Add(clientId, nowUtc);
    }
  }

  /// <summary>
  /// Buffers the valid plays and counts the client as listener of the hours they started in. Plays shorter than
  /// <see cref="StatisticsLimits.MinSeconds"/>, older than <see cref="StatisticsLimits.MaxAgeHours"/> hours, in the future or of
  /// records outside the groups of the client are ignored.
  /// </summary>
  /// <param name="clientId">Id of the reporting client.</param>
  /// <param name="groups">Groups of the client.</param>
  /// <param name="plays">The reported plays.</param>
  /// <param name="nowUtc">The current time in UTC.</param>
  public async Task Report(string clientId, IList<Guid> groups, IList<PlayReportRequest> plays, DateTime nowUtc)
  {
    var candidates = plays
      .Where(p => p.RecordId != null)
      .Where(p => p.ListenedSeconds >= StatisticsLimits.MinSeconds)
      .Select(p => (Play: p, StartedAt: p.StartedAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(p.StartedAt, DateTimeKind.Utc) : p.StartedAt.ToUniversalTime()))
      .Where(p => p.StartedAt >= nowUtc.AddHours(-StatisticsLimits.MaxAgeHours) && p.StartedAt <= nowUtc.AddMinutes(StatisticsLimits.MaxClockSkewMinutes))
      .ToList();
    var allowedRecords = (await records.InGroups(candidates.Select(p => p.Play.RecordId!.Value), groups).ConfigureAwait(false)).ToHashSet();
    var valid = candidates
      .Where(p => allowedRecords.Contains(p.Play.RecordId!.Value))
      .Select(p => new PlayReport
      {
        RecordId = p.Play.RecordId!.Value,
        StartedAt = p.StartedAt > nowUtc ? nowUtc : p.StartedAt,
        ListenedSeconds = p.Play.ListenedSeconds,
        Completed = p.Play.Completed,
        Skipped = p.Play.Skipped,
      })
      .ToList();
    buffer.Add(valid);
    foreach (var play in valid)
    {
      listeners.Add(clientId, play.StartedAt);
    }
  }
}
