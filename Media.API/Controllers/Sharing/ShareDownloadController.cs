using Asp.Versioning;
using Media.API.Services.Sharing;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Contracts.Services.Sharing;
using Media.Application.Models.Library;
using Media.Application.Models.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Media.API.Controllers.Sharing;

/// <summary>
/// Public pages to open shared content and to download shared records without login.
/// </summary>
[ApiController]
[AllowAnonymous]
[ApiVersionNeutral]
[Route("media/s")]
public class ShareDownloadController(IShareLinkRepository linkRepository, IRecordRepository recordRepository, IShareArchiveService archive, IShareLinkRevoker revoker,
  SharePages pages) : ControllerBase
{
  private const string ListenGrantCookie = "mml_listen_grant";

  /// <summary>
  /// Opens the app with the content of a shared search or record.
  /// </summary>
  [HttpGet("open")]
  public ContentResult OpenApp()
  {
    return Html(pages.Open());
  }

  /// <summary>
  /// Shows what a share link contains. The link is not used by opening the page, so link previews of messengers do not use it up. A link
  /// is revoked, if its creator may not share all of its records anymore.
  /// </summary>
  /// <param name="token">Secret token of the link.</param>
  [HttpGet("download/{token}")]
  public async Task<ContentResult> Preview(string token)
  {
    var link = linkRepository.Find(ShareTokens.Hash(token), DateTime.UtcNow);
    if (link == null || !await revoker.KeepIfAllowed(link).ConfigureAwait(false))
    {
      return Html(pages.Invalid(), StatusCodes.Status410Gone);
    }

    return Html(pages.Download(link.RecordIds.Count, link.SingleUse, link.ExpiresAt, link.AllowListening ? token : null));
  }

  /// <summary>
  /// Streams a record of a share link, which allows listening, for playback in the browser. Multi use links are not used up by streaming.
  /// The first stream of a single use link uses it up and sets a listen grant cookie, which allows only this browser to keep listening
  /// to the records of the link until it expires.
  /// </summary>
  /// <param name="token">Secret token of the link.</param>
  /// <param name="index">Position of the record in the link.</param>
  /// <response code="404">If the link does not allow listening or has no record at this position.</response>
  /// <response code="410">If the link is expired, used without a valid listen grant, revoked or unknown.</response>
  [HttpGet("stream/{token}/{index:int}")]
  public async Task<IActionResult> Stream(string token, int index)
  {
    var link = await FindForListening(token).ConfigureAwait(false);
    if (link == null)
    {
      return StatusCode(StatusCodes.Status410Gone);
    }

    var stream = link.AllowListening && index >= 0 && index < link.RecordIds.Count ? archive.Open(link.RecordIds[index]) : null;
    if (stream == null)
    {
      return NotFound();
    }

    if (!await MayListen(link, token).ConfigureAwait(false))
    {
      await stream.Stream.DisposeAsync().ConfigureAwait(false);
      return StatusCode(StatusCodes.Status410Gone);
    }

    Response.Headers.ContentDisposition = "inline";
    return File(stream.Stream, stream.MimeType, enableRangeProcessing: true);
  }

  /// <summary>
  /// Returns the titles and artists of the records of a share link, which allows listening, in the order of the link. Records which no longer
  /// exist are null. Like streaming, the first request of a single use link uses it up and sets the listen grant cookie.
  /// </summary>
  /// <param name="token">Secret token of the link.</param>
  /// <response code="404">If the link does not allow listening.</response>
  /// <response code="410">If the link is expired, used without a valid listen grant, revoked or unknown.</response>
  [HttpGet("stream/{token}/titles")]
  public async Task<IActionResult> Titles(string token)
  {
    var link = await FindForListening(token).ConfigureAwait(false);
    if (link == null)
    {
      return StatusCode(StatusCodes.Status410Gone);
    }

    if (!link.AllowListening)
    {
      return NotFound();
    }

    if (!await MayListen(link, token).ConfigureAwait(false))
    {
      return StatusCode(StatusCodes.Status410Gone);
    }

    var records = recordRepository.GetRecordsByIds(link.RecordIds).ToDictionary(r => r.RecordId);
    return Ok(link.RecordIds.Select(id => records.TryGetValue(id, out var r) ? new { title = r.Title, artist = r.Artist } : null).ToList());
  }

  /// <summary>
  /// Downloads the records of a share link: a single record as audio file, multiple records as zip archive. Files are named by their titles and contain the current metadata as tags.
  /// </summary>
  /// <param name="token">Secret token of the link.</param>
  [HttpPost("download/{token}")]
  public async Task<IActionResult> Download(string token)
  {
    var now = DateTime.UtcNow;
    var link = linkRepository.Find(ShareTokens.Hash(token), now);
    if (link == null || !await revoker.KeepIfAllowed(link).ConfigureAwait(false) || !await linkRepository.TryUse(link.Id, now))
    {
      return Html(pages.Invalid(), StatusCodes.Status410Gone);
    }

    if (link.RecordIds.Count == 1)
    {
      var record = recordRepository.GetRecordsByIds(link.RecordIds).FirstOrDefault();
      var stream = archive.Open(link.RecordIds[0]);
      if (stream == null)
      {
        return NotFound();
      }

      var file = record == null ? stream.Stream : await archive.Tag(stream, record).ConfigureAwait(false);
      return File(file, stream.MimeType, ShareFileNames.Create(stream, new HashSet<string>()));
    }

    var bodyControl = HttpContext.Features.Get<IHttpBodyControlFeature>();
    bodyControl?.AllowSynchronousIO = true;

    Response.ContentType = "application/zip";
    var disposition = new ContentDispositionHeaderValue("attachment");
    disposition.SetHttpFileName(string.Create(CultureInfo.InvariantCulture, $"Records_{now:yyyy-MM-dd}.zip"));
    Response.Headers.ContentDisposition = disposition.ToString();
    await archive.WriteZip(link.RecordIds, Response.Body, HttpContext.RequestAborted).ConfigureAwait(false);
    return new EmptyResult();
  }

  private async Task<ShareLink?> FindForListening(string token)
  {
    Response.Headers.CacheControl = "no-store";
    var link = linkRepository.FindForListening(ShareTokens.Hash(token), DateTime.UtcNow);
    return link != null && await revoker.KeepIfAllowed(link, cached: true).ConfigureAwait(false) ? link : null;
  }

  private async Task<bool> MayListen(ShareLink link, string token)
  {
    var now = DateTime.UtcNow;
    if (link.ListenGrantHash != null)
    {
      return Request.Cookies.TryGetValue(ListenGrantCookie, out var grant)
        && now < link.ExpiresAt
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(ShareTokens.Hash(grant)), Encoding.UTF8.GetBytes(link.ListenGrantHash));
    }

    if (!link.SingleUse)
    {
      return true;
    }

    var secret = ShareTokens.Create();
    if (!await linkRepository.TryUseForListening(link.Id, now, ShareTokens.Hash(secret)).ConfigureAwait(false))
    {
      return false;
    }

    Response.Cookies.Append(ListenGrantCookie, secret, new CookieOptions
    {
      HttpOnly = true,
      Secure = true,
      SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
      Path = $"{Request.PathBase}/media/s/stream/{Uri.EscapeDataString(token)}",
      Expires = link.ExpiresAt,
    });
    return true;
  }

  private ContentResult Html(string html, int status = StatusCodes.Status200OK)
  {
    Response.Headers.CacheControl = "no-store";
    return new ContentResult { Content = html, ContentType = "text/html; charset=utf-8", StatusCode = status };
  }
}
