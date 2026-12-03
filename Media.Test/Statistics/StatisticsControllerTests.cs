using Media.API.Contracts;
using Media.API.Controllers;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Models.Statistics;
using Media.Application.Types;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Statistics;

public class StatisticsControllerTests
{
  private static readonly Guid Group = Guid.NewGuid();
  private readonly Mock<IStatisticsEvaluationRepository> repository = new();
  private readonly Mock<ISettingRepository> settings = new();
  private readonly Mock<IRecordRepository> records = new();
  private readonly Mock<ILivestreamRepository> livestreams = new();
  private readonly Mock<IAuthorizationClient> authClient = new();
  private readonly ListenerCounter listeners = new();
  private readonly PlayBuffer buffer = new();
  private readonly HashSet<Guid> foreign = [];

  public StatisticsControllerTests()
  {
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns(string.Empty);
    authClient.Setup(a => a.GetGroups("client", It.IsAny<bool>())).ReturnsAsync([Group]);
    records.Setup(r => r.InGroups(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>()))
      .ReturnsAsync((IEnumerable<Guid> ids, IList<Guid> groups) => [.. ids.Where(id => groups.Contains(Group) && !foreign.Contains(id))]);
    livestreams.Setup(r => r.InGroups(It.IsAny<IEnumerable<Guid>>(), It.IsAny<IList<Guid>>()))
      .ReturnsAsync((IEnumerable<Guid> ids, IList<Guid> groups) => [.. ids.Where(id => groups.Contains(Group) && !foreign.Contains(id))]);
  }

  private StatisticsController Create(string role = "Client")
  {
    var claims = new List<Claim> { new("sub", "client"), new("role", role) };
    var reports = new PlayReportService(settings.Object, records.Object, livestreams.Object, buffer, listeners);
    return new StatisticsController(repository.Object, settings.Object, authClient.Object, reports)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private static PlayReportRequest Play(int seconds = 60, DateTime? startedAt = null, Guid? record = null) =>
    new() { RecordId = record ?? Guid.NewGuid(), StartedAt = startedAt ?? DateTime.UtcNow.AddMinutes(-5), ListenedSeconds = seconds };

  [Fact]
  public async Task Report_AddsValidPlaysAndCountsTheListenerInTheHourOfThePlay()
  {
    var started = DateTime.UtcNow.AddHours(-3);
    var livestream = new PlayReportRequest { LivestreamId = Guid.NewGuid(), StartedAt = started, ListenedSeconds = 30 };

    var result = await Create().Report([Play(startedAt: started), livestream]);

    Assert.IsType<NoContentResult>(result);
    Assert.Equal(2, buffer.Take().Count);
    var count = Assert.Single(listeners.Counts(DateTime.UtcNow));
    Assert.Equal((started.Hour, 1), (count.HourUtc.Hour, count.HourListeners));
  }

  [Fact]
  public async Task Report_IgnoresShortOldFutureAmbiguousAndForeignPlays()
  {
    var foreignRecord = Guid.NewGuid();
    foreign.Add(foreignRecord);
    var ambiguous = Play();
    ambiguous.LivestreamId = Guid.NewGuid();

    await Create().Report([
      Play(seconds: StatisticsLimits.MinSeconds - 1),
      Play(startedAt: DateTime.UtcNow.AddDays(-2)),
      Play(startedAt: DateTime.UtcNow.AddHours(1)),
      ambiguous,
      new PlayReportRequest { StartedAt = DateTime.UtcNow, ListenedSeconds = 60 },
      Play(record: foreignRecord),
    ]);

    Assert.Empty(buffer.Take());
    Assert.Empty(listeners.Counts(DateTime.UtcNow));
  }

  [Fact]
  public async Task Report_RejectsTooManyPlays()
  {
    var result = await Create().Report([.. Enumerable.Range(0, StatisticsLimits.MaxPlays + 1).Select(_ => Play())]);

    Assert.IsType<BadRequestResult>(result);
  }

  [Fact]
  public async Task Report_IgnoresPlaysIfDisabledOrSentByAnAdmin()
  {
    await Create("Admin").Report([Play()]);
    settings.Setup(s => s.Get(StatisticsSettings.EnabledKey, It.IsAny<string>())).Returns("false");
    await Create().Report([Play()]);

    Assert.Empty(buffer.Take());
    authClient.Verify(a => a.GetGroups(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }

  [Fact]
  public void Evaluations_RejectInvalidPeriods()
  {
    var controller = Create("Admin");
    var day = new DateOnly(2026, 1, 1);

    Assert.IsType<BadRequestResult>(controller.Summary(day, day.AddDays(-1)).Result);
    Assert.IsType<BadRequestResult>(controller.Timeline(day, day.AddDays(StatisticsLimits.MaxDays)).Result);
    Assert.IsType<BadRequestResult>(controller.Heatmap(day, day.AddYears(StatisticsLimits.MaxYears), yearly: true).Result);
    Assert.Null(controller.Top(day, day.AddDays(6)).Result);
    repository.Verify(r => r.Top(It.Is<StatisticsPeriod>(p => p.From == day && !p.Yearly), StatisticsDimension.Record, StatisticsMetric.Plays, 10));
    Assert.IsType<BadRequestResult>(controller.Trends(day, day.AddDays(-1)).Result);
    Assert.IsType<BadRequestResult>(controller.Discovered(day, day.AddDays(StatisticsLimits.MaxDays)).Result);
    Assert.IsType<BadRequestResult>(controller.Genres(day, day.AddYears(StatisticsLimits.MaxYears), yearly: true).Result);
  }

  [Fact]
  public void Evaluations_LimitTheNumberOfEntries()
  {
    var controller = Create("Admin");
    var day = new DateOnly(2026, 1, 1);

    controller.Trends(day, day, take: 1000);
    controller.Discovered(day, day, take: 0);
    controller.Genres(day, day, take: 1000);

    repository.Verify(r => r.Trends(It.IsAny<StatisticsPeriod>(), StatisticsDimension.Record, StatisticsLimits.MaxTake));
    repository.Verify(r => r.Discovered(It.IsAny<StatisticsPeriod>(), 1));
    repository.Verify(r => r.GenreTrend(It.IsAny<StatisticsPeriod>(), StatisticsLimits.MaxGenres));
  }
}
