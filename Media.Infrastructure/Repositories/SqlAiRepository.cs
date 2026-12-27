using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models.Ai;
using Media.Application.Types;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Media.Infrastructure.Repositories;

public class SqlAiRepository(Func<ApplicationDBContext> contextFactory, IAiJobNotifier? notifier = null) : IAiRepository
{
  private const string CustomPromptName = "Custom";

  public IList<AiPromptTemplate> Templates()
  {
    using var context = contextFactory();
    return [.. AiPrompts.BuiltIn, .. context.AiPromptTemplates.OrderBy(t => t.Name).AsEnumerable().Select(Map)];
  }

  public AiPromptTemplate? SaveTemplate(AiPromptTemplate template)
  {
    if (AiPrompts.FindBuiltIn(template.TemplateId) != null)
    {
      return null;
    }

    using var context = contextFactory();
    var entity = template.TemplateId == Guid.Empty ? null : context.AiPromptTemplates.FirstOrDefault(t => t.TemplateId == template.TemplateId);
    if (entity == null)
    {
      if (template.TemplateId != Guid.Empty)
      {
        return null;
      }

      entity = new DBContext.Models.AiPromptTemplate();
      context.AiPromptTemplates.Add(entity);
    }

    var changed = entity.Prompt != template.Prompt.Trim() || entity.Mode != (int)template.Mode;
    entity.Name = template.Name.Trim();
    entity.Prompt = template.Prompt.Trim();
    entity.Mode = (int)template.Mode;
    context.SaveChanges();
    if (changed && template.TemplateId != Guid.Empty)
    {
      PrepareAgain([.. context.AiGenreSettings.Where(s => s.Transcribe && s.TemplateId == template.TemplateId).Select(s => s.GenreId)]);
    }

    return Map(entity);
  }

  public bool DeleteTemplate(Guid templateId)
  {
    using var context = contextFactory();
    var entity = context.AiPromptTemplates.FirstOrDefault(t => t.TemplateId == templateId);
    if (entity == null)
    {
      return false;
    }

    var genres = context.AiGenreSettings.Where(s => s.Transcribe && s.TemplateId == templateId).Select(s => s.GenreId).ToList();
    context.AiGenreSettings.Where(s => s.TemplateId == templateId).ExecuteUpdate(setter => setter.SetProperty(s => s.TemplateId, (Guid?)null));
    context.AiPromptTemplates.Remove(entity);
    context.SaveChanges();
    PrepareAgain(genres);
    return true;
  }

  public IList<AiGenreSetting> GenreSettings()
  {
    using var context = contextFactory();
    var settings = context.AiGenreSettings.AsNoTracking().ToList();
    var genres = context.Genres.OrderBy(g => g.Name).Select(g => new { g.GenreId, g.Name }).ToList();
    return
    [
      Map(settings.FirstOrDefault(s => s.GenreId == null), null, null),
      .. genres.Select(g => Map(settings.FirstOrDefault(s => s.GenreId == g.GenreId), g.GenreId, g.Name)),
    ];
  }

  public bool SaveGenreSetting(AiGenreSetting setting)
  {
    using var context = contextFactory();
    if (setting.GenreId.HasValue && !context.Genres.Any(g => g.GenreId == setting.GenreId))
    {
      return false;
    }

    if (setting.TemplateId.HasValue && AiPrompts.FindBuiltIn(setting.TemplateId.Value) == null
      && !context.AiPromptTemplates.Any(t => t.TemplateId == setting.TemplateId))
    {
      return false;
    }

    var entity = context.AiGenreSettings.FirstOrDefault(s => s.GenreId == setting.GenreId);
    if (entity == null)
    {
      entity = new DBContext.Models.AiGenreSetting { GenreId = setting.GenreId };
      context.AiGenreSettings.Add(entity);
    }

    var customPrompt = string.IsNullOrWhiteSpace(setting.CustomPrompt) ? null : setting.CustomPrompt.Trim();
    var promptChanged = entity.TemplateId != setting.TemplateId
      || (setting.TemplateId == null && (entity.CustomPrompt != customPrompt || entity.CustomMode != (int)setting.CustomMode));
    entity.Transcribe = setting.Transcribe;
    entity.TemplateId = setting.TemplateId;
    entity.CustomPrompt = customPrompt;
    entity.CustomMode = (int)setting.CustomMode;
    entity.TitleMode = (int)setting.TitleMode;
    context.SaveChanges();
    if (promptChanged && setting.Transcribe)
    {
      PrepareAgain([setting.GenreId]);
    }

    return true;
  }

  public AiRecordPlan? Plan(Guid recordId)
  {
    using var context = contextFactory();
    var record = context.Records
      .Where(r => r.RecordId == recordId)
      .Select(r => new { r.Title, r.FilePath, r.Checksum, r.GenreId, r.TitleFromFileName, r.OwnerInstance, r.Duration, Language = r.Language == null ? null : r.Language.Name })
      .FirstOrDefault();
    if (record == null)
    {
      return null;
    }

    var setting = context.AiGenreSettings.AsNoTracking().FirstOrDefault(s => s.GenreId == record.GenreId);
    AiPrompt? prompt = null;
    if (setting?.TemplateId is { } templateId)
    {
      var template = AiPrompts.FindBuiltIn(templateId)
        ?? context.AiPromptTemplates.Where(t => t.TemplateId == templateId).AsEnumerable().Select(Map).FirstOrDefault();
      prompt = template == null ? null : new AiPrompt(template.Name, template.Prompt, template.Mode);
    }
    else if (!string.IsNullOrWhiteSpace(setting?.CustomPrompt))
    {
      prompt = new AiPrompt(CustomPromptName, setting.CustomPrompt, (AiPromptMode)setting.CustomMode);
    }

    return new AiRecordPlan(
      recordId,
      record.Title,
      Path.Combine(record.FilePath, record.Checksum),
      setting?.Transcribe == true,
      prompt,
      record.TitleFromFileName && record.OwnerInstance == Env.INSTANCE,
      (AiTitleMode)(setting?.TitleMode ?? 0),
      record.OwnerInstance == Env.INSTANCE,
      record.Duration,
      record.Language);
  }

  public bool HasOpenJob(Guid recordId)
  {
    using var context = contextFactory();
    return context.AiJobs.Any(j => j.RecordId == recordId && !j.Failed);
  }

  public AiTitleMode TitleMode(string? genre)
  {
    using var context = contextFactory();
    return (AiTitleMode)context.AiGenreSettings
      .Where(s => string.IsNullOrEmpty(genre) ? s.GenreId == null : s.Genre != null && s.Genre.Name == genre)
      .Select(s => s.TitleMode)
      .FirstOrDefault();
  }

  public void Enqueue(IEnumerable<Guid> recordIds, AiJobStep step, bool force)
  {
    using var context = contextFactory();
    var ids = recordIds.Distinct().ToList();
    var existing = context.AiJobs.Where(j => ids.Contains(j.RecordId)).ToDictionary(j => j.RecordId);
    var now = DateTime.UtcNow;
    foreach (var id in context.Records.Where(r => ids.Contains(r.RecordId)).Select(r => r.RecordId).ToList())
    {
      if (!existing.TryGetValue(id, out var job))
      {
        job = new DBContext.Models.AiJob { RecordId = id, Step = (int)step, CreatedAt = now };
        context.AiJobs.Add(job);
      }
      else if (job.Failed || (int)step < job.Step)
      {
        job.Step = (int)step;
      }

      job.Force |= force;
      job.Outline = job.Step <= (int)AiJobStep.Prepare ? null : job.Outline;
      job.Failed = false;
      job.Attempts = 0;
      job.LastError = null;
      job.NextAttemptAt = now;
    }

    context.SaveChanges();
    notifier?.JobsChanged();
  }

  // prepares the transcripts of the genres, null for the records without genre, again, except those changed by an admin
  private void PrepareAgain(List<Guid?> genres)
  {
    if (genres.Count == 0)
    {
      return;
    }

    using var context = contextFactory();
    var withoutGenre = genres.Contains(null);
    var genreIds = genres.OfType<Guid>().ToList();
    var ids = context.RecordTranscripts
      .Where(t => t.EditedAt == null)
      .Where(t => (t.Record.GenreId.HasValue && genreIds.Contains(t.Record.GenreId.Value)) || (withoutGenre && t.Record.GenreId == null))
      .Select(t => t.RecordId)
      .ToList();
    Enqueue(ids, AiJobStep.Prepare, false);
  }

  public int EnqueueMissing()
  {
    using var context = contextFactory();
    var genres = context.AiGenreSettings.Where(s => s.Transcribe).Select(s => s.GenreId).ToList();
    var withoutGenre = genres.Contains(null);
    var genreIds = genres.OfType<Guid>().ToList();
    var ids = context.Records
      .Where(r => (r.GenreId.HasValue && genreIds.Contains(r.GenreId.Value)) || (withoutGenre && r.GenreId == null))
      .Where(r => r.Transcript == null && !context.AiJobs.Any(j => j.RecordId == r.RecordId))
      .Select(r => r.RecordId)
      .ToList();
    Enqueue(ids, AiJobStep.Transcribe, false);
    return ids.Count;
  }

  public AiJob? NextDue(DateTime now, AiJobStep fromStep, AiJobStep toStep, IReadOnlyCollection<Guid> excluded, bool byStep = false)
  {
    using var context = contextFactory();
    var ids = excluded.ToList();
    return context.AiJobs
      .Where(j => j.Step >= (int)fromStep && j.Step <= (int)toStep && !ids.Contains(j.RecordId))
      .Where(j => !j.Failed && j.NextAttemptAt <= now)
      .OrderBy(j => byStep ? j.Step : 0)
      .ThenBy(j => j.NextAttemptAt)
      .ThenBy(j => j.CreatedAt)
      .Select(j => new { Job = j, j.Record.Title })
      .AsEnumerable()
      .Select(j => Map(j.Job, j.Title))
      .FirstOrDefault();
  }

  public void Update(AiJob job)
  {
    using var context = contextFactory();
    context.AiJobs
      .Where(j => j.RecordId == job.RecordId)
      .ExecuteUpdate(setter => setter
        .SetProperty(j => j.Step, (int)job.Step)
        .SetProperty(j => j.Force, job.Force)
        .SetProperty(j => j.Outline, job.Outline)
        .SetProperty(j => j.Attempts, job.Attempts)
        .SetProperty(j => j.NextAttemptAt, job.NextAttemptAt)
        .SetProperty(j => j.LastError, job.LastError)
        .SetProperty(j => j.Failed, job.Failed));
  }

  public bool Remove(Guid recordId)
  {
    using var context = contextFactory();
    return context.AiJobs.Where(j => j.RecordId == recordId).ExecuteDelete() > 0;
  }

  public AiJobs Jobs(AiJobFilter filter, int skip, int take)
  {
    using var context = contextFactory();
    var text = filter.Text;
    var steps = filter.Steps.Select(s => (int)s).ToList();
    var running = filter.Running.ToList();
    var waiting = filter.States.Contains(AiJobState.Waiting);
    var runs = filter.States.Contains(AiJobState.Running);
    var retrying = filter.States.Contains(AiJobState.Retrying);
    var failed = filter.States.Contains(AiJobState.Failed);
    var query = context.AiJobs
      .Where(j => string.IsNullOrEmpty(text) || EF.Functions.ILike(j.Record.Title, $"%{text}%"))
      .Where(j => steps.Count == 0 || steps.Contains(j.Step));
    if (filter.States.Count > 0)
    {
      query = query.Where(j =>
        (runs && running.Contains(j.RecordId))
        || (failed && j.Failed)
        || (waiting && !j.Failed && j.Attempts == 0 && !running.Contains(j.RecordId))
        || (retrying && !j.Failed && j.Attempts > 0 && !running.Contains(j.RecordId)));
    }

    return new AiJobs
    {
      TotalCount = query.Count(),
      Items = [.. query
        .OrderBy(j => j.CreatedAt)
        .ThenBy(j => j.RecordId)
        .Skip(skip)
        .Take(take)
        .Select(j => new { Job = j, j.Record.Title })
        .AsEnumerable()
        .Select(j => Map(j.Job, j.Title))],
    };
  }

  public bool Retry(Guid recordId)
  {
    using var context = contextFactory();
    var retried = context.AiJobs
      .Where(j => j.RecordId == recordId)
      .ExecuteUpdate(setter => setter
        .SetProperty(j => j.Failed, false)
        .SetProperty(j => j.Attempts, 0)
        .SetProperty(j => j.LastError, (string?)null)
        .SetProperty(j => j.NextAttemptAt, DateTime.UtcNow)) > 0;
    notifier?.JobsChanged();
    return retried;
  }

  private static AiPromptTemplate Map(DBContext.Models.AiPromptTemplate template) => new()
  {
    TemplateId = template.TemplateId,
    Name = template.Name,
    Prompt = template.Prompt,
    Mode = (AiPromptMode)template.Mode,
  };

  private static AiGenreSetting Map(DBContext.Models.AiGenreSetting? setting, Guid? genreId, string? genreName) => new()
  {
    GenreId = genreId,
    GenreName = genreName,
    Transcribe = setting?.Transcribe ?? false,
    TemplateId = setting?.TemplateId,
    CustomPrompt = setting?.CustomPrompt,
    CustomMode = (AiPromptMode)(setting?.CustomMode ?? 0),
    TitleMode = (AiTitleMode)(setting?.TitleMode ?? 0),
  };

  private static AiJob Map(DBContext.Models.AiJob job, string title) => new()
  {
    RecordId = job.RecordId,
    Title = title,
    Step = (AiJobStep)job.Step,
    Force = job.Force,
    Outline = job.Outline,
    Attempts = job.Attempts,
    NextAttemptAt = job.NextAttemptAt,
    LastError = job.LastError,
    Failed = job.Failed,
    CreatedAt = job.CreatedAt,
  };
}
