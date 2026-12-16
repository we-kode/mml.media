using Media.Application.Contracts.Repositories;
using Media.Application.Models.Ai;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;

namespace Media.Infrastructure.Repositories;

public class SqlTranscriptRepository(Func<ApplicationDBContext> contextFactory) : ITranscriptRepository
{
  public Transcript? Get(Guid recordId)
  {
    using var context = contextFactory();
    return context.RecordTranscripts
      .AsNoTracking()
      .Where(t => t.RecordId == recordId)
      .Select(t => new Transcript
      {
        RecordId = t.RecordId,
        RawText = t.RawText,
        PreparedText = t.PreparedText,
        Prompt = t.Prompt,
        CreatedAt = t.CreatedAt,
        EditedAt = t.EditedAt,
      })
      .FirstOrDefault();
  }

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
        EditedAt = edited ? now : null,
      });
      context.SaveChanges();
      return true;
    }

    // the condition is checked by the update itself, so an edit of an admin during the processing is never replaced
    var query = context.RecordTranscripts.Where(t => t.RecordId == transcript.RecordId);
    if (edited)
    {
      return query.ExecuteUpdate(setter => setter
        .SetProperty(t => t.RawText, transcript.RawText)
        .SetProperty(t => t.PreparedText, prepared)
        .SetProperty(t => t.Prompt, transcript.Prompt)
        .SetProperty(t => t.EditedAt, now)) > 0;
    }

    return query
      .Where(t => force || t.EditedAt == null)
      .ExecuteUpdate(setter => setter
        .SetProperty(t => t.RawText, transcript.RawText)
        .SetProperty(t => t.PreparedText, prepared)
        .SetProperty(t => t.Prompt, transcript.Prompt)
        .SetProperty(t => t.CreatedAt, now)
        .SetProperty(t => t.EditedAt, (DateTime?)null)) > 0;
  }
}
