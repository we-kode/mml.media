using Asp.Versioning;
using Media.API.Contracts;
using Media.API.Extensions;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Application.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class RecordController(
  IRecordRepository recordRepository,
  IArtistRepository artistsRepository,
  IGenreRepository genresRepository,
  IAlbumRepository albumsRepository,
  IRecordService recordsService,
  ILanguageRepository languageRepository,
  ICoverLoader coverLoader,
  IAuthorizationClient authClient,
  IConfiguration configuration,
  ISemanticSearch semanticSearch,
  ITranscriptRepository transcriptRepository,
  IAiRepository aiRepository) : ControllerBase
{
  private readonly long maxCoverSize = configuration.GetValue("Records:MaxCoverSizeMb", 8L) * 1024 * 1024;

  /// <summary>
  /// Loads a list of existing records.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of records</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Records"/></returns>
  [HttpPost("list")]
  public async Task<Records> List([FromBody] Contracts.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var records = recordRepository.List(filter, await WithSemanticMatches(tagFilter.Map(), filter), !isAdmin, clientGroups, skip, take);
    HideGroups(records.Items);
    return records;
  }

  /// <summary>
  /// Loads a list of existing records grouped by folder.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of records</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="RecordFolders"/></returns>
  [HttpPost("listFolder")]
  public async Task<RecordFolders> ListFolder([FromBody] Contracts.TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return recordRepository.ListFolder(filter, await WithSemanticMatches(tagFilter.Map(), filter), !isAdmin, clientGroups, skip, take);
  }

  private async Task<Application.Contracts.Repositories.TagFilter> WithSemanticMatches(Application.Contracts.Repositories.TagFilter tagFilter, string? filter)
  {
    tagFilter.SemanticMatches = await semanticSearch.Matches(filter).ConfigureAwait(false);
    return tagFilter;
  }

  /// <summary>
  /// Returns the transcript of a record.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <response code="404">If the record or its transcript does not exist.</response>
  /// <response code="403">If the record is not in a group of the client.</response>
  [HttpGet("{id:Guid}/transcript")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status403Forbidden)]
  public async Task<ActionResult<Transcript>> GetTranscript(Guid id)
  {
    if (!recordRepository.Exists(id))
    {
      return NotFound();
    }

    if (!HttpContext.IsAdmin() && !recordRepository.IsInGroup(id, await HttpContext.ClientGroups(authClient)))
    {
      return Forbid();
    }

    var transcript = transcriptRepository.Get(id);
    return transcript == null ? NotFound() : transcript;
  }

  /// <summary>
  /// Creates or changes the transcript of a record. A transcript changed by an admin is never replaced by the automatic processing.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="request">The texts.</param>
  /// <response code="404">If the record does not exist.</response>
  [HttpPut("{id:Guid}/transcript")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult SaveTranscript(Guid id, [FromBody] TranscriptRequest request)
  {
    if (!recordRepository.Exists(id))
    {
      return NotFound();
    }

    transcriptRepository.Save(new Transcript
    {
      RecordId = id,
      RawText = request.RawText,
      PreparedText = request.PreparedText,
      Prompt = transcriptRepository.Get(id)?.Prompt,
    }, edited: true);
    aiRepository.Enqueue([id], AiJobStep.Embed, force: false);
    return Ok();
  }

  /// <summary>
  /// Returns records similar to the record: versions with the same title first, then records with similar transcripts.
  /// </summary>
  /// <param name="id">The record.</param>
  /// <param name="take">Maximum number of records.</param>
  /// <response code="404">If the record does not exist.</response>
  /// <response code="403">If the record is not in a group of the client.</response>
  [HttpGet("{id:Guid}/similar")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status403Forbidden)]
  public async Task<ActionResult<Records>> Similar(Guid id, [FromQuery] int take = 20)
  {
    if (!recordRepository.Exists(id))
    {
      return NotFound();
    }

    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    if (!isAdmin && !recordRepository.IsInGroup(id, clientGroups))
    {
      return Forbid();
    }

    var ids = await semanticSearch.Similar(id, !isAdmin, clientGroups, Math.Clamp(take, 1, Application.Constants.List.Take)).ConfigureAwait(false);
    var records = recordRepository.GetRecordsByIds(ids).OrderBy(r => ids.IndexOf(r.RecordId)).ToList();
    HideGroups(records);
    return new Records { TotalCount = records.Count, Items = records };
  }

  /// <summary>
  /// Deletes a list of existing records.
  /// </summary>
  /// <param name="ids">ids of the records to be removed.</param>
  [HttpPost("deleteList")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> DeleteList([FromBody] IList<Guid> ids)
  {
    foreach (var id in ids)
    {
      await recordsService.DeleteRecord(id).ConfigureAwait(false);
    }

    return Ok();
  }

  /// <summary>
  /// Deletes a list of record folders.
  /// </summary>
  /// <param name="data"><see cref="RecordFolder"/> to be deleted.</param>
  [HttpPost("deleteFolders")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> DeleteFolders([FromBody] IList<Contracts.RecordFolder> data)
  {
    await recordsService.DeleteFolders(data.Select(f => f.Map())).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Assigns records to multiple groups.
  /// </summary>
  /// <param name="request">Records to be assigned.</param>
  [HttpPost("assign")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult Assign([FromBody] AssignmentRequest request)
  {
    recordRepository.Assign(request.Items, request.InitGroups, request.Groups);
    return Ok();
  }

  /// <summary>
  /// Assigns folders to multiple groups.
  /// </summary>
  /// <param name="request">Folders to be assigned.</param>
  [HttpPost("assignFolder")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult AssignFolder([FromBody] AssignFolderRequest request)
  {
    recordRepository.AssignFolder(request.Items.Select(f => f.Map()), request.InitGroups, request.Groups);
    return Ok();
  }

  /// <summary>
  /// Loads selected groups
  /// </summary>
  /// <param name="ids">ids of the items to load groups from.</param>
  [HttpPost("assignedGroups")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public Groups AssignedGroups([FromBody] List<Guid> items)
  {
    return recordRepository.GetAssignedGroups(items);
  }

  /// <summary>
  /// Loads selected folder groups
  /// </summary>
  /// <param name="ids">ids of the items to load groups from.</param>
  [HttpPost("assignedFolderGroups")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public Groups AssignedFolderGroups([FromBody] List<Contracts.RecordFolder> items)
  {
    return recordRepository.GetAssignedFolderGroups(items.Select(f => f.Map()));
  }

  /// <summary>
  /// Locks or unlocks records.
  /// </summary>
  /// <param name="request">Records to be locked or unlocked.</param>
  [HttpPost("lock")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult Lock([FromBody] ItemsRequest request)
  {
    recordRepository.Lock(request.Items);
    return Ok();
  }

  /// <summary>
  /// Locks or unlocks items in folders.
  /// </summary>
  /// <param name="request">Folders to be locked or unlocked.</param>
  [HttpPost("lockFolder")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public IActionResult LockFolder([FromBody] FolderItemsRequest request)
  {
    recordRepository.LockFolder(request.Items.Select(f => f.Map()));
    return Ok();
  }

  /// <summary>
  /// Loads one existing record.
  /// </summary>
  /// <param name="id">id of the record to be loaded.</param>
  /// <returns><see cref="Record"/> of given id</returns>
  /// <response code="404">If record does not exist.</response>
  /// <response code="403">If record is not in group of client.</response>
  [HttpGet("{id:Guid}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status403Forbidden)]
  public async Task<ActionResult<Record>> Get(Guid id)
  {
    if (!recordRepository.Exists(id))
    {
      return NotFound();
    }

    if (!HttpContext.IsAdmin() && !recordRepository.IsInGroup(id, await HttpContext.ClientGroups(authClient)))
    {
      return Forbid();
    }

    var record = recordRepository.GetRecord(id);
    HideGroups([record]);
    return record;
  }

  /// <summary>
  /// Changes record. Records owned by another instance only get groups and lock changed.
  /// </summary>
  /// <param name="request">New Record to store.</param>
  /// <response code="400">If the cover is no JPEG or PNG image or larger than `Records:MaxCoverSizeMb`.</response>
  /// <response code="404">If record does not exists.</response>
  [HttpPost()]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> Post([FromBody] RecordChangeRequest request)
  {
    if (!recordRepository.Exists(request.RecordId))
    {
      return NotFound();
    }

    var cover = request.Cover ?? [];
    if (cover.Length > 0 && (cover.Length > maxCoverSize || cover.ToContentType() == null))
    {
      return BadRequest();
    }

    await recordsService.Update(request.Map(), cover, request.RemoveCover).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Loads records of given checksums.
  /// </summary>
  /// <param name="checksums">Checksums of records to be loaded.</param>
  [HttpPost("check")]
  public async Task<ActionResult<List<Record>>> Check([FromBody] List<string> checksums)
  {
    var clientGroups = await HttpContext.ClientGroups(authClient);
    var records = recordRepository.GetRecords(checksums, clientGroups);
    HideGroups(records);
    return records;
  }

  private void HideGroups(IEnumerable<Record> records)
  {
    if (HttpContext.IsAdmin())
    {
      return;
    }

    foreach (var record in records)
    {
      record.Groups = [];
    }
  }

  /// <summary>
  /// Loads cover by file name.
  /// </summary>
  /// <param name="fileName">The name of file to be loaded.</param>
  /// <returns>The cover</returns>
  [HttpGet("cover/{fileName}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<IActionResult> GetCover(string fileName)
  {
    var coverData = await coverLoader.Load(fileName);
    if (coverData == null)
    {
      return NotFound();
    }

    return File(coverData, coverData.ToContentType() ?? "image/jpeg");
  }

  #region obsolete
  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpGet("bitrates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrates endpoint")]
  public GenreBitrates Bitrates()
  {
    return genresRepository.Bitrates();
  }

  /// <summary>
  /// Returns available bitrates.
  /// </summary>
  [HttpPost("bitrates")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrates endpoint")]
  public IActionResult Bitrates([FromBody] List<GenreBitrate> bitrates)
  {
    genresRepository.UpdateBitrates(bitrates);
    return Ok();
  }

  /// <summary>
  /// Removes one bitrate.
  /// </summary>
  [HttpDelete("bitrate/{genreId:Guid}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/bitrate/{id} endpoint")]
  public IActionResult Bitrate(Guid genreId)
  {
    if (!genresRepository.Exists(genreId))
    {
      return NotFound();
    }

    genresRepository.DeleteBitrate(genreId);
    return Ok();
  }

  /// <summary>
  /// Loads a list of artists.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of artists.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Artists"/></returns>
  [HttpGet("artists")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/artist/artists endpoint")]
  public async Task<Artists> GetArtists([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return artistsRepository.List(filter, !isAdmin, clientGroups, skip, take);
  }

  /// <summary>
  /// Loads a list of genres.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of genres</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Artists"/></returns>
  [HttpGet("genres")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/genre/genres endpoint")]
  public async Task<Genres> GetGenres([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return genresRepository.List(filter, !isAdmin, clientGroups, skip, take);
  }

  /// <summary>
  /// Loads a list of albums.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of albums.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Albums"/></returns>
  [HttpGet("albums")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/album/albums endpoint")]
  public async Task<Albums> GetAlbums([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return albumsRepository.List(filter, !isAdmin, clientGroups, skip, take);
  }

  /// <summary>
  /// Loads a list of languages.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of albums.</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Languages"/></returns>
  [HttpGet("languages")]
  [MapToApiVersion(1.0)]
  [Obsolete("Use /media/language/languages endpoint")]
  public async Task<Languages> GetLanguages([FromQuery] string? filter, [FromQuery] int skip = Application.Constants.List.Skip, [FromQuery] int take = Application.Constants.List.Take)
  {
    var isAdmin = HttpContext.IsAdmin();
    var clientGroups = await HttpContext.ClientGroups(authClient);
    return languageRepository.ListLanguages(filter, !isAdmin, clientGroups, skip, take);
  }
  #endregion
}
