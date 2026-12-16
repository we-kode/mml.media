using Asp.Versioning;
using Media.API.Contracts;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models.Ai;
using Media.Application.Types;
using Media.Infrastructure.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Controllers;

/// <summary>
/// Settings, prompts and jobs of the AI processing of records.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class AiController(
  AiSettingsService settingsService,
  IAiRepository aiRepository,
  AiActivity activity) : ControllerBase
{
  /// <summary>
  /// Returns which AI features are available. Clients use it to show transcripts and the semantic search.
  /// </summary>
  [HttpGet("status")]
  public AiStatus Status() => settingsService.Status();

  /// <summary>
  /// Returns the settings without API keys.
  /// </summary>
  [HttpGet("settings")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public AiSettingsResponse GetSettings() => settingsService.Settings();

  /// <summary>
  /// Stores the settings. API keys are kept if null and removed if empty. A changed embedding API removes all embeddings;
  /// transcribed records without embeddings of the configured model are embedded again.
  /// </summary>
  /// <response code="400">If an endpoint is no http(s) URL, the language code or the effort level is invalid.</response>
  [HttpPost("settings")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  public async Task<IActionResult> SaveSettings([FromBody] AiSettingsRequest request)
  {
    if (!request.IsValid())
    {
      return BadRequest();
    }

    await settingsService.Save(request).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Sends a small request to the transcription, chat or embedding API. The passed settings are used instead of the stored
  /// ones, so they can be tested before saving; a key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="api">transcription, chat or embedding.</param>
  /// <param name="request">The settings to test or null to test the stored settings.</param>
  /// <response code="400">If an endpoint is no http(s) URL, the language code or the effort level is invalid.</response>
  /// <response code="404">If the API is unknown.</response>
  [HttpPost("test/{api}")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<AiTestResponse>> Test(
    [FromRoute] string api,
    [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AiSettingsRequest? request = null)
  {
    if (request != null && !request.IsValid())
    {
      return BadRequest();
    }

    var result = await settingsService.Test(api, request).ConfigureAwait(false);
    return result == null ? NotFound() : result;
  }

  /// <summary>
  /// Returns the built-in and the admin defined prompt templates.
  /// </summary>
  [HttpGet("templates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IList<AiPromptTemplate> Templates() => aiRepository.Templates();

  /// <summary>
  /// Creates or changes a prompt template. Built-in templates cannot be changed.
  /// </summary>
  /// <response code="404">If the template does not exist or is built-in.</response>
  [HttpPost("templates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public ActionResult<AiPromptTemplate> SaveTemplate([FromBody] AiPromptTemplateRequest request)
  {
    var template = aiRepository.SaveTemplate(new AiPromptTemplate
    {
      TemplateId = request.TemplateId ?? Guid.Empty,
      Name = request.Name,
      Prompt = request.Prompt,
      Mode = request.Mode,
    });
    return template == null ? NotFound() : template;
  }

  /// <summary>
  /// Removes a prompt template. Genres using it are no longer prepared.
  /// </summary>
  /// <response code="404">If the template does not exist or is built-in.</response>
  [HttpDelete("templates/{templateId:Guid}")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult DeleteTemplate([FromRoute] Guid templateId) => aiRepository.DeleteTemplate(templateId) ? Ok() : NotFound();

  /// <summary>
  /// Returns the settings of all genres. The first entry is the setting of the records without genre.
  /// </summary>
  [HttpGet("genres")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IList<AiGenreSetting> Genres() => aiRepository.GenreSettings();

  /// <summary>
  /// Changes the setting of one genre or of the records without genre.
  /// </summary>
  /// <response code="404">If the genre or the template does not exist.</response>
  [HttpPost("genres")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult SaveGenre([FromBody] AiGenreSettingRequest request)
  {
    return aiRepository.SaveGenreSetting(new AiGenreSetting
    {
      GenreId = request.GenreId,
      Transcribe = request.Transcribe,
      TemplateId = request.TemplateId,
      CustomPrompt = request.CustomPrompt,
      CustomMode = request.CustomMode,
    }) ? Ok() : NotFound();
  }

  /// <summary>
  /// Returns a page of the pending, running and failed jobs, oldest first. The running job contains its step and progress.
  /// </summary>
  /// <param name="request">Filter and page of the jobs.</param>
  [HttpPost("jobs")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public AiJobs Jobs([FromBody] AiJobsRequest request)
  {
    var jobs = aiRepository.Jobs(request.FailedOnly, request.Filter, Math.Max(request.Skip, 0), Math.Clamp(request.Take, 1, List.Take));
    foreach (var job in jobs.Items)
    {
      var run = activity.Find(job.RecordId);
      job.Running = run != null;
      if (run != null)
      {
        job.Step = run.Job.Step;
        job.Progress = run.Progress;
      }

      job.Outline = null;
    }

    return jobs;
  }

  /// <summary>
  /// Cancels the job of a record. A running job is stopped. The record keeps the transcript created so far.
  /// </summary>
  /// <response code="404">If the record has no job.</response>
  [HttpDelete("jobs/{recordId:Guid}")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult Cancel([FromRoute] Guid recordId)
  {
    var removed = aiRepository.Remove(recordId);
    var running = activity.Cancel(recordId);
    return removed || running ? Ok() : NotFound();
  }

  /// <summary>
  /// Makes a failed job due again.
  /// </summary>
  /// <response code="404">If the record has no job.</response>
  [HttpPost("jobs/{recordId:Guid}/retry")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult Retry([FromRoute] Guid recordId) => aiRepository.Retry(recordId) ? Ok() : NotFound();

  /// <summary>
  /// Creates jobs for all records of transcribed genres, which have no transcript and no job.
  /// </summary>
  /// <returns>The number of created jobs.</returns>
  [HttpPost("backfill")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public int Backfill() => aiRepository.EnqueueMissing();

  /// <summary>
  /// Processes the records again from the transcription on, also if their genre is not transcribed.
  /// Transcripts edited by an admin are only replaced if forced.
  /// </summary>
  [HttpPost("reprocess")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult Reprocess([FromBody] AiReprocessRequest request)
  {
    aiRepository.Enqueue(request.RecordIds, AiJobStep.Transcribe, request.Force);
    return Ok();
  }
}
