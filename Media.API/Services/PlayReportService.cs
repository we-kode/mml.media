using Media.API.Contracts;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Models.Statistics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Services;

/// <summary>
/// Validates the plays reported by clients and buffers them for the anonymous statistics.
/// </summary>
public class PlayReportService(
  ISettingRepository settings,
  IRecordRepository records,
  ILivestreamRepository livestreams,
  PlayBuffer buffer,
  ListenerCounter listeners)
{
  /// <summary>
  /// Whether statistics are recorded.
  /// </summary>
  public bool IsEnabled() => StatisticsSettings.Enabled(settings.Get(StatisticsSettings.EnabledKey, string.Empty));

  /// <summary>
  /// Buffers the valid plays and counts the client as listener of the hours they started in. Plays shorter than
  /// <see cref="StatisticsLimits.MinSeconds"/>, older than <see cref="StatisticsLimits.MaxAgeHours"/> hours, in the future or of
  /// records and livestreams outside the groups of the client are ignored.
  /// </summary>
  /// <param name="clientId">Id of the reporting client.</param>
  /// <param name="groups">Groups of the client.</param>
  /// <param name="plays">The reported plays.</param>
  /// <param name="nowUtc">The current time in UTC.</param>
  public async Task Report(string clientId, IList<Guid> groups, IList<PlayReportRequest> plays, DateTime nowUtc)
  {
    var candidates = plays
      .Where(p => (p.RecordId == null) != (p.LivestreamId == null))
      .Where(p => p.ListenedSeconds >= StatisticsLimits.MinSeconds)
      .Select(p => (Play: p, StartedAt: p.StartedAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(p.StartedAt, DateTimeKind.Utc) : p.StartedAt.ToUniversalTime()))
      .Where(p => p.StartedAt >= nowUtc.AddHours(-StatisticsLimits.MaxAgeHours) && p.StartedAt <= nowUtc.AddMinutes(StatisticsLimits.MaxClockSkewMinutes))
      .ToList();
    var allowedRecords = (await records.InGroups(candidates.Where(p => p.Play.RecordId != null).Select(p => p.Play.RecordId!.Value), groups).ConfigureAwait(false)).ToHashSet();
    var allowedLivestreams = (await livestreams.InGroups(candidates.Where(p => p.Play.LivestreamId != null).Select(p => p.Play.LivestreamId!.Value), groups).ConfigureAwait(false)).ToHashSet();
    var valid = candidates
      .Where(p => p.Play.RecordId is Guid recordId ? allowedRecords.Contains(recordId) : allowedLivestreams.Contains(p.Play.LivestreamId!.Value))
      .Select(p => new PlayReport
      {
        RecordId = p.Play.RecordId,
        LivestreamId = p.Play.LivestreamId,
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
