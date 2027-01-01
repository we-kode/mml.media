using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System;
using System.Collections.Generic;

namespace Media.Application.Contracts.Repositories.Ai;

/// <summary>
/// Stores prompt templates, genre settings and jobs of the AI processing.
/// </summary>
public interface IAiRepository
{
  /// <summary>
  /// Returns the built-in and the admin defined templates.
  /// </summary>
  IList<AiPromptTemplate> Templates();

  /// <summary>
  /// Creates or updates an admin defined template and returns it. Built-in templates cannot be changed.
  /// Existing transcripts are kept.
  /// </summary>
  /// <param name="template">The template. An empty id creates a new template.</param>
  /// <returns>The saved template or null if the template does not exist or is built-in.</returns>
  AiPromptTemplate? SaveTemplate(AiPromptTemplate template);

  /// <summary>
  /// Removes an admin defined template. Genres using it are no longer prepared. Existing transcripts are kept.
  /// </summary>
  /// <param name="templateId">Id of the template.</param>
  /// <returns>False if the template does not exist or is built-in.</returns>
  bool DeleteTemplate(Guid templateId);

  /// <summary>
  /// Returns the settings of all genres and of the records without genre. Genres without setting are returned as not transcribed.
  /// </summary>
  IList<AiGenreSetting> GenreSettings();

  /// <summary>
  /// Saves the setting of one genre or of the records without genre. Existing transcripts are kept.
  /// </summary>
  /// <param name="setting">The setting.</param>
  /// <returns>False if the genre or the template does not exist.</returns>
  bool SaveGenreSetting(AiGenreSetting setting);

  /// <summary>
  /// Returns what the AI processing does with the record or null if the record does not exist.
  /// </summary>
  /// <param name="recordId">The record.</param>
  AiRecordPlan? Plan(Guid recordId);

  /// <summary>
  /// Returns what the titles of the records of a genre are created from. The setting of a genre only applies while the genre is
  /// transcribed, otherwise it is the beginning of the text.
  /// </summary>
  /// <param name="genre">Name of the genre or null for the records without genre.</param>
  AiTitleMode TitleMode(string? genre);

  /// <summary>
  /// Returns whether new records of a genre are transcribed.
  /// </summary>
  /// <param name="genre">Name of the genre or null for the records without genre.</param>
  bool Transcribes(string? genre);

  /// <summary>
  /// Returns whether the record has a job, which did not fail finally.
  /// </summary>
  /// <param name="recordId">The record.</param>
  bool HasOpenJob(Guid recordId);

  /// <summary>
  /// Creates jobs for the records or resets their existing jobs, keeping the earliest step.
  /// </summary>
  /// <param name="recordIds">The records.</param>
  /// <param name="step">The first step to process.</param>
  /// <param name="force">Whether transcripts edited by an admin are replaced.</param>
  void Enqueue(IEnumerable<Guid> recordIds, AiJobStep step, bool force);

  /// <summary>
  /// Creates jobs for all records of transcribed genres without transcript and without job.
  /// </summary>
  /// <returns>The number of created jobs.</returns>
  int EnqueueMissing();

  /// <summary>
  /// Returns the next job due, whose next step is in the range of the steps, or null.
  /// </summary>
  /// <param name="now">The current time.</param>
  /// <param name="fromStep">The first step of the range.</param>
  /// <param name="toStep">The last step of the range.</param>
  /// <param name="excluded">Records whose jobs are not returned, e.g. because they are processed right now.</param>
  /// <param name="byStep">Whether a job of an earlier step is returned first, otherwise the job due longest.</param>
  AiJob? NextDue(DateTime now, AiJobStep fromStep, AiJobStep toStep, IReadOnlyCollection<Guid> excluded, bool byStep = false);

  /// <summary>
  /// Stores the progress of a job.
  /// </summary>
  /// <param name="job">The job.</param>
  void Update(AiJob job);

  /// <summary>
  /// Removes the job of a record.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <returns>Whether the record had a job.</returns>
  bool Remove(Guid recordId);

  /// <summary>
  /// Returns a page of the jobs matching the <paramref name="filter"/>, oldest first.
  /// </summary>
  /// <param name="filter">States, steps and text of the returned jobs.</param>
  /// <param name="skip">Number of skipped jobs.</param>
  /// <param name="take">Number of returned jobs.</param>
  AiJobs Jobs(AiJobFilter filter, int skip, int take);

  /// <summary>
  /// Makes a failed job due again.
  /// </summary>
  /// <param name="recordId">The record of the job.</param>
  /// <returns>False if the record has no job.</returns>
  bool Retry(Guid recordId);
}
