using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Models.Ai;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Media.Infrastructure.Repositories.Ai;

public class SqlTranscriptRepository(Func<ApplicationDBContext> contextFactory) : ITranscriptRepository
{
  public Transcript? Get(Guid recordId)
  {
    using var context = contextFactory();
    var transcript = context.RecordTranscripts
      .AsNoTracking()
      .Where(t => t.RecordId == recordId)
      .Select(t => new { Transcript = new Transcript
      {
        RecordId = t.RecordId,
        RawText = t.RawText,
        PreparedText = t.PreparedText,
        Prompt = t.Prompt,
        CreatedAt = t.CreatedAt,
        EditedAt = t.EditedAt,
      }, t.Segments })
      .FirstOrDefault();
    if (transcript == null)
    {
      return null;
    }

    transcript.Transcript.Segments = transcript.Segments == null
      ? []
      : JsonSerializer.Deserialize<List<TranscriptSegment>>(transcript.Segments, Json) ?? [];
    return transcript.Transcript;
  }

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  private static string? Serialize(IList<TranscriptSegment> segments) =>
    segments.Count == 0 ? null : JsonSerializer.Serialize(segments, Json);

  public bool Save(Transcript transcript, bool edited, bool force = false)
  {
    using var context = contextFactory();
    var now = DateTime.UtcNow;
    var prepared = string.IsNullOrWhiteSpace(transcript.PreparedText) ? null : transcript.PreparedText;
    if (!context.RecordTranscripts.Any(t => t.RecordId == transcript.RecordId))
    {
      context.RecordTranscripts.Add(new DBContext.Models.RecordTranscript
      {
        RecordId = transcript.RecordId,
        CreatedAt = now,
        RawText = transcript.RawText,
        PreparedText = prepared,
        Prompt = transcript.Prompt,
        Segments = edited ? null : Serialize(transcript.Segments),
        EditedAt = edited ? now : null,
      });
      context.SaveChanges();
      return true;
    }

    // the condition is checked by the update itself, so an edit of an admin during the processing is never replaced
    var query = context.RecordTranscripts.Where(t => t.RecordId == transcript.RecordId);
    if (edited)
    {
      // the times belong to the transcribed text, so they are removed when an admin changes it
      var rawText = transcript.RawText;
      return query.ExecuteUpdate(setter => setter
        .SetProperty(t => t.Segments, t => t.RawText == rawText ? t.Segments : null)
        .SetProperty(t => t.RawText, transcript.RawText)
        .SetProperty(t => t.PreparedText, prepared)
        .SetProperty(t => t.Prompt, transcript.Prompt)
        .SetProperty(t => t.EditedAt, now)) > 0;
    }

    return query
      .Where(t => force || t.EditedAt == null)
      .ExecuteUpdate(setter => setter
        .SetProperty(t => t.RawText, transcript.RawText)
        .SetProperty(t => t.Segments, Serialize(transcript.Segments))
        .SetProperty(t => t.PreparedText, prepared)
        .SetProperty(t => t.Prompt, transcript.Prompt)
        .SetProperty(t => t.CreatedAt, now)
        .SetProperty(t => t.EditedAt, (DateTime?)null)) > 0;
  }
}
