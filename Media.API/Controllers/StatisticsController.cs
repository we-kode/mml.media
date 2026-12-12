using Asp.Versioning;
using Media.API.Contracts;
using Media.API.Extensions;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Media.Application.Models.Statistics;
using Media.Application.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Media.API.Controllers;

[ApiController]
[ApiVersion(1.0)]
[ApiVersion(2.0)]
[Route("api/v{version:apiVersion}/media/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class StatisticsController(
  IStatisticsEvaluationRepository repository,
  ISettingRepository settings,
  IAuthorizationClient authClient,
  PlayReportService reports) : ControllerBase
{
  /// <summary>
  /// Adds finished plays of streamed records and livestreams of the client to the anonymous statistics, see
  /// <see cref="PlayReportService.Report"/>. Reports are ignored if statistics are disabled or sent by an admin.
  /// </summary>
  /// <param name="plays">The finished plays.</param>
  /// <response code="400">If more than <see cref="StatisticsLimits.MaxPlays"/> plays are reported.</response>
  [HttpPost("report")]
  [EnableRateLimiting(RateLimits.Statistics)]
  [ProducesResponseType(StatusCodes.Status204NoContent)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  public async Task<IActionResult> Report([FromBody] IList<PlayReportRequest> plays)
  {
    if (plays.Count > StatisticsLimits.MaxPlays)
    {
      return BadRequest();
    }

    var clientId = User.FindFirst("sub")?.Value;
    if (!HttpContext.IsAdmin() && !string.IsNullOrEmpty(clientId) && reports.IsEnabled())
    {
      await reports.Report(clientId, await HttpContext.ClientGroups(authClient).ConfigureAwait(false), plays, DateTime.UtcNow).ConfigureAwait(false);
    }

    return NoContent();
  }

  /// <summary>
  /// Returns whether statistics are recorded, their retentions and the first day and year with counters.
  /// </summary>
  [HttpGet("status")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public StatisticsStatus Status()
  {
    var (firstDay, firstYear) = repository.Range();
    return new StatisticsStatus
    {
      Enabled = StatisticsSettings.Enabled(settings.Get(StatisticsSettings.EnabledKey, string.Empty)),
      RetentionDays = StatisticsSettings.RetentionDays(settings.Get(StatisticsSettings.RetentionDaysKey, string.Empty)),
      Years = StatisticsSettings.Years(settings.Get(StatisticsSettings.YearsKey, string.Empty)),
      FirstDay = firstDay,
      FirstYear = firstYear,
    };
  }

  /// <summary>
  /// Returns the key figures of the period and of the period before with the same length.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("summary")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<StatisticsSummary> Summary([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, repository.Summary);

  /// <summary>
  /// Returns the entries with the most plays, listened time or the highest share of skipped plays in the period.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="dimension">What the plays are grouped by.</param>
  /// <param name="metric">What the entries are ranked by.</param>
  /// <param name="take">Number of entries, at most <see cref="StatisticsLimits.MaxTake"/>.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("top")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<IList<StatisticsTopItem>> Top(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] StatisticsDimension dimension = StatisticsDimension.Record,
    [FromQuery] StatisticsMetric metric = StatisticsMetric.Plays,
    [FromQuery] int take = 10,
    [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, period => repository.Top(period, dimension, metric, Math.Clamp(take, 1, StatisticsLimits.MaxTake)));

  /// <summary>
  /// Returns the entries whose plays increased or decreased most compared to the period before with the same length.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="dimension">What the plays are grouped by.</param>
  /// <param name="take">Number of rising and of falling entries, at most <see cref="StatisticsLimits.MaxTake"/>.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("trends")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<StatisticsTrends> Trends(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] StatisticsDimension dimension = StatisticsDimension.Record,
    [FromQuery] int take = 5,
    [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, period => repository.Trends(period, dimension, Math.Clamp(take, 1, StatisticsLimits.MaxTake)));

  /// <summary>
  /// Returns the records played for the first time in the period, the most played first. Empty if no counters exist before the period.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="take">Number of records, at most <see cref="StatisticsLimits.MaxTake"/>.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("discovered")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<IList<StatisticsTopItem>> Discovered(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] int take = 10,
    [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, period => repository.Discovered(period, Math.Clamp(take, 1, StatisticsLimits.MaxTake)));

  /// <summary>
  /// Returns the plays of the most played genres per week, month or year of the period.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="take">Number of genres, at most <see cref="StatisticsLimits.MaxGenres"/>.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("genres")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<StatisticsGenreTrend> Genres(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] int take = 5,
    [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, period => repository.GenreTrend(period, Math.Clamp(take, 1, StatisticsLimits.MaxGenres)));

  /// <summary>
  /// Returns the cells of a heatmap of the period.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="layout">Rows and columns of the heatmap.</param>
  /// <param name="utcOffset">Offset of the viewer's time zone to UTC in minutes, used for the hours of the day.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("heatmap")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<IList<StatisticsHeatmapCell>> Heatmap(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] HeatmapLayout layout = HeatmapLayout.WeekdayHour,
    [FromQuery] int utcOffset = 0,
    [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, period => repository.Heatmap(period, layout, Math.Clamp(utcOffset, -14 * 60, 14 * 60)));

  /// <summary>
  /// Returns the counters per day or, in yearly periods, per year.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("timeline")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<IList<StatisticsTimelinePoint>> Timeline([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, repository.Timeline);

  /// <summary>
  /// Returns the usage of the livestreams in the period: listeners at the same time, share of HLS, listening sessions and availability.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("livestreams")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<IList<StatisticsLivestreamUsage>> Livestreams([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] bool yearly = false) =>
    Evaluate(from, to, yearly, repository.Livestreams);

  /// <summary>
  /// Returns the records which were not played in the period, newest first.
  /// </summary>
  /// <param name="from">First day of the period.</param>
  /// <param name="to">Last day of the period.</param>
  /// <param name="yearly">Whether the whole years of the period are evaluated.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk.</param>
  /// <response code="400">If the period is invalid or too long.</response>
  [HttpGet("unplayed")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public ActionResult<Records> Unplayed(
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to,
    [FromQuery] bool yearly = false,
    [FromQuery] int skip = List.Skip,
    [FromQuery] int take = List.Take) =>
    Evaluate(from, to, yearly, period => repository.Unplayed(period, Math.Max(skip, 0), Math.Clamp(take, 1, StatisticsLimits.MaxTake)));

  private ActionResult<T> Evaluate<T>(DateOnly from, DateOnly to, bool yearly, Func<StatisticsPeriod, T> evaluate)
  {
    var invalid = from > to || (yearly ? to.Year - from.Year >= StatisticsLimits.MaxYears : to.DayNumber - from.DayNumber >= StatisticsLimits.MaxDays);
    return invalid ? BadRequest() : evaluate(new StatisticsPeriod { From = from, To = to, Yearly = yearly });
  }
}
