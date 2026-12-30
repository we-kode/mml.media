using Asp.Versioning;
using Media.API.Authorization;
using Media.API.Contracts.Ai;
using Media.API.Extensions;
using Media.API.Services.Ai;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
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

namespace Media.API.Controllers.Ai;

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
  IAiSuggester suggester,
  AiActivity activity,
  IAuthorizationClient authClient) : ControllerBase
{
  /// <summary>
  /// Time after which a suggestion is given up.
  /// </summary>
  public static readonly TimeSpan SuggestionTimeout = TimeSpan.FromMinutes(5);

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
  [RequirePermission(Permissions.Settings.Ai)]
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
  /// Sends a small request to the transcription, chat, embedding or image API. The passed settings are used instead of the stored
  /// ones, so they can be tested before saving; a key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The settings to test or null to test the stored settings.</param>
  /// <response code="400">If an endpoint is no http(s) URL, the language code or the effort level is invalid.</response>
  /// <response code="404">If the API is unknown.</response>
  [HttpPost("test/{api}")]
  [RequirePermission(Permissions.Settings.Ai)]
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
  /// Returns the models of the transcription, chat, embedding or image API with the passed settings; a key of null uses the stored key, an empty key none.
  /// </summary>
  /// <param name="api">transcription, chat, embedding or image.</param>
  /// <param name="request">The settings to use.</param>
  /// <response code="400">If an endpoint is no http(s) URL, the language code or the effort level is invalid.</response>
  /// <response code="404">If the API is unknown.</response>
  [HttpPost("models/{api}")]
  [RequirePermission(Permissions.Settings.Ai)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<AiModelsResponse>> Models([FromRoute] string api, [FromBody] AiSettingsRequest request)
  {
    if (!request.IsValid())
    {
      return BadRequest();
    }

    var result = await settingsService.Models(api, request).ConfigureAwait(false);
    return result == null ? NotFound() : result;
  }

  /// <summary>
  /// Returns which values the AI can suggest for a record. Nothing is available, if the AI processing is disabled, a needed API is not
  /// configured or the record belongs to another instance.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  /// <response code="404">If the record does not exist.</response>
  [HttpGet("suggestions/{recordId:Guid}")]
  [RequirePermission(Permissions.Records.Edit)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public ActionResult<AiSuggestions> Suggestions([FromRoute] Guid recordId, [FromQuery] string? genre = null)
  {
    var available = suggester.Available(recordId, genre, settingsService.Current());
    return available == null ? NotFound() : available;
  }

  /// <summary>
  /// Suggests a title for a record from its content. Nothing is stored.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <response code="404">If the record does not exist.</response>
  /// <response code="409">If no title can be suggested with the current settings.</response>
  [HttpPost("suggestions/{recordId:Guid}/title")]
  [RequirePermission(Permissions.Records.Edit)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  public Task<ActionResult<AiSuggestionResponse>> SuggestTitle([FromRoute] Guid recordId, [FromQuery] string? genre = null, CancellationToken cancellationToken = default) =>
    Suggest(recordId, genre, available => available.Title, (configuration, token) => suggester.Title(recordId, genre, configuration, token), cancellationToken);

  /// <summary>
  /// Detects the languages of a record from its content, also if its genre is not transcribed. Nothing is stored.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <response code="404">If the record does not exist.</response>
  /// <response code="409">If the language cannot be detected with the current settings.</response>
  [HttpPost("suggestions/{recordId:Guid}/language")]
  [RequirePermission(Permissions.Records.Edit)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  public Task<ActionResult<AiSuggestionResponse>> SuggestLanguage([FromRoute] Guid recordId, CancellationToken cancellationToken = default) =>
    Suggest(recordId, null, available => available.Language, (configuration, token) => suggester.Language(recordId, configuration, token), cancellationToken);

  /// <summary>
  /// Creates a cover from a description with the image API. Nothing is stored.
  /// </summary>
  /// <param name="request">The description.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <response code="409">If the AI processing is disabled or no image API is configured.</response>
  [HttpPost("cover")]
  [RequirePermission(Permissions.Covers.Create, Permissions.Covers.Edit)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  public async Task<ActionResult<AiCoverResponse>> DesignCover([FromBody] AiCoverRequest request, CancellationToken cancellationToken = default)
  {
    var configuration = settingsService.Current();
    if (!settingsService.Status().CoverDesign)
    {
      return Conflict();
    }

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(SuggestionTimeout);
    try
    {
      var image = await suggester.Cover(request.Description, configuration, timeout.Token).ConfigureAwait(false);
      return new AiCoverResponse { Success = true, Image = image };
    }
    catch (Exception e) when (AiSettingsService.IsRequestError(e) && !cancellationToken.IsCancellationRequested)
    {
      return new AiCoverResponse { Success = false, Message = AiSettingsService.ErrorMessage(e) };
    }
  }

  private async Task<ActionResult<AiSuggestionResponse>> Suggest(
    Guid recordId,
    string? genre,
    Func<AiSuggestions, bool> isAvailable,
    Func<AiConfiguration, CancellationToken, Task<string?>> suggest,
    CancellationToken cancellationToken)
  {
    var configuration = settingsService.Current();
    if (suggester.Available(recordId, genre, configuration) is not { } available)
    {
      return NotFound();
    }

    if (!isAvailable(available))
    {
      return Conflict();
    }

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(SuggestionTimeout);
    try
    {
      return new AiSuggestionResponse { Success = true, Value = await suggest(configuration, timeout.Token).ConfigureAwait(false) };
    }
    catch (Exception e) when (AiSettingsService.IsRequestError(e) && !cancellationToken.IsCancellationRequested)
    {
      return new AiSuggestionResponse { Success = false, Message = AiSettingsService.ErrorMessage(e) };
    }
  }

  /// <summary>
  /// Returns the built-in and the admin defined prompt templates.
  /// </summary>
  [HttpGet("templates")]
  [RequirePermission(Permissions.AiTemplates.View, Permissions.AiGenres.View)]
  public IList<AiPromptTemplate> Templates() => aiRepository.Templates();

  /// <summary>
  /// Creates or changes a prompt template. Built-in templates cannot be changed.
  /// </summary>
  /// <response code="404">If the template does not exist or is built-in.</response>
  [HttpPost("templates")]
  [RequirePermission(Permissions.AiTemplates.Create, Permissions.AiTemplates.Edit)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<AiPromptTemplate>> SaveTemplate([FromBody] AiPromptTemplateRequest request)
  {
    if (!await HttpContext.HasPermission(authClient, request.TemplateId.HasValue ? Permissions.AiTemplates.Edit : Permissions.AiTemplates.Create))
    {
      return Forbid();
    }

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
  [RequirePermission(Permissions.AiTemplates.Delete)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult DeleteTemplate([FromRoute] Guid templateId) => aiRepository.DeleteTemplate(templateId) ? Ok() : NotFound();

  /// <summary>
  /// Returns the settings of all genres. The first entry is the setting of the records without genre.
  /// </summary>
  [HttpGet("genres")]
  [RequirePermission(Permissions.AiGenres.View, Permissions.AiGenres.Edit)]
  public IList<AiGenreSetting> Genres() => aiRepository.GenreSettings();

  /// <summary>
  /// Changes the setting of one genre or of the records without genre.
  /// </summary>
  /// <response code="404">If the genre or the template does not exist.</response>
  [HttpPost("genres")]
  [RequirePermission(Permissions.AiGenres.Edit)]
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
      TitleMode = request.TitleMode,
    }) ? Ok() : NotFound();
  }

  /// <summary>
  /// Returns a page of the pending, running and failed jobs, oldest first. The running job contains its step and its progress over all steps.
  /// </summary>
  /// <param name="request">Filter and page of the jobs.</param>
  [HttpPost("jobs")]
  [RequirePermission(Permissions.AiJobs.View)]
  public AiJobs Jobs([FromBody] AiJobsRequest request)
  {
    var filter = new AiJobFilter
    {
      States = request.States is { Count: > 0 } states ? states : request.FailedOnly ? [AiJobState.Failed] : [],
      Steps = request.Steps ?? [],
      Running = activity.Running,
      Text = request.Filter,
    };
    var jobs = aiRepository.Jobs(filter, Math.Max(request.Skip, 0), Math.Clamp(request.Take, 1, List.Take));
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
  /// Returns whether a record is processed or waits for its processing, so an opened transcript is updated afterwards.
  /// </summary>
  /// <param name="recordId">The record.</param>
  [HttpGet("jobs/{recordId:Guid}")]
  [RequirePermission(Permissions.Transcripts.View, Permissions.AiJobs.View)]
  public AiProcessingResponse Processing([FromRoute] Guid recordId) => new()
  {
    Processing = settingsService.Status().Enabled && (activity.Find(recordId) != null || aiRepository.HasOpenJob(recordId)),
  };

  /// <summary>
  /// Cancels the job of a record. A running job is stopped. The record keeps the transcript created so far.
  /// </summary>
  /// <response code="404">If the record has no job.</response>
  [HttpDelete("jobs/{recordId:Guid}")]
  [RequirePermission(Permissions.AiJobs.Cancel)]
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
  [RequirePermission(Permissions.AiJobs.Start)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public IActionResult Retry([FromRoute] Guid recordId) => aiRepository.Retry(recordId) ? Ok() : NotFound();

  /// <summary>
  /// Creates jobs for all records of transcribed genres, which have no transcript and no job.
  /// </summary>
  /// <returns>The number of created jobs.</returns>
  [HttpPost("backfill")]
  [RequirePermission(Permissions.AiJobs.Reprocess)]
  public int Backfill() => aiRepository.EnqueueMissing();

  /// <summary>
  /// Processes the records again from the transcription on, also if their genre is not transcribed.
  /// Transcripts edited by an admin are only replaced if forced.
  /// </summary>
  [HttpPost("reprocess")]
  [RequirePermission(Permissions.AiJobs.Reprocess)]
  public IActionResult Reprocess([FromBody] AiReprocessRequest request)
  {
    aiRepository.Enqueue(request.RecordIds, AiJobStep.Transcribe, request.Force);
    return Ok();
  }
}
