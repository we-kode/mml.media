using Media.Application.Models.Evaluation;
using Media.Application.Types.Evaluation;
using Media.DBContext;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.Evaluation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Evaluation;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database.
/// </summary>
public sealed class SqlStatisticsRepositoryTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private static readonly DateTime Noon = new(2025, 6, 11, 12, 0, 0, DateTimeKind.Utc);
  private static readonly DateOnly Day = new(2025, 6, 11);
  private string connection = string.Empty;
  private SqlStatisticsRepository repository = null!;
  private SqlStatisticsEvaluationRepository evaluation = null!;
  private readonly Guid rock = Guid.NewGuid();
  private readonly Guid artist = Guid.NewGuid();
  private readonly Guid yesterday = Guid.NewGuid();
  private readonly Guid yesterdayLive = Guid.NewGuid();
  private readonly Guid other = Guid.NewGuid();
  private readonly Guid livestream = Guid.NewGuid();

  private ApplicationDBContext Context() =>
    new(new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql(connection).Options);

  public async ValueTask InitializeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    connection = new NpgsqlConnectionStringBuilder(Server) { Database = $"media_test_{Guid.NewGuid():N}" }.ConnectionString;
    using var context = Context();
    await context.Database.MigrateAsync();
    context.Genres.Add(new Genre { GenreId = rock, Name = "Rock" });
    context.Artists.Add(new Artist { ArtistId = artist, Name = "Band" });
    context.Records.AddRange(
      Record(yesterday, "Yesterday", TimeSpan.FromMinutes(3), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
      Record(yesterdayLive, "Yesterday (Live)", TimeSpan.FromMinutes(4), new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
      Record(other, "Other", TimeSpan.FromMinutes(2), new DateTime(2022, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
    context.Livestreams.Add(new Livestream { RecordId = livestream, Title = "Radio" });
    await context.SaveChangesAsync();
    repository = new SqlStatisticsRepository(Context);
    evaluation = new SqlStatisticsEvaluationRepository(Context);
  }

  public async ValueTask DisposeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    NpgsqlConnection.ClearAllPools();
    using var context = Context();
    await context.Database.EnsureDeletedAsync();
  }

  private DBContext.Models.Record Record(Guid id, string title, TimeSpan duration, DateTime date) => new()
  {
    RecordId = id,
    Title = title,
    Duration = duration,
    Date = date,
    FilePath = id.ToString(),
    Checksum = id.ToString(),
    GenreId = rock,
    ArtistId = artist,
  };

  private static void RequireDatabase() => Assert.SkipWhen(string.IsNullOrEmpty(Server), "MEDIA_TEST_DATABASE is not set.");

  private static PlayReport Play(Guid record, int seconds, DateTime? startedAt = null, bool completed = false, bool skipped = false) =>
    new() { RecordId = record, StartedAt = startedAt ?? Noon, ListenedSeconds = seconds, Completed = completed, Skipped = skipped };

  private static StatisticsPeriod Days(DateOnly from, DateOnly to) => new() { From = from, To = to };

  private static StatisticsPeriod Years(int from, int to) => new() { From = new DateOnly(from, 1, 1), To = new DateOnly(to, 12, 31), Yearly = true };

  [Fact]
  public async Task Add_SumsPlaysPerDayAndLimitsToTheDuration()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 100, completed: true), Play(yesterday, 1000, skipped: true), Play(Guid.NewGuid(), 50)]);

    using var context = Context();
    var row = await context.StatsRecordDaily.SingleAsync(TestContext.Current.CancellationToken);
    Assert.Equal((2, 1, 1, 100L + 180), (row.Plays, row.CompletedPlays, row.Skips, row.ListenedSeconds));
    var hour = await context.StatsHourly.SingleAsync(TestContext.Current.CancellationToken);
    Assert.Equal((2, 280L), (hour.Plays, hour.ListenedSeconds));
  }

  [Fact]
  public async Task Add_AddsToStoredCounters()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 30, completed: true)]);
    await repository.SetListeners([new ListenerCount(Noon, 1, Day, 1)]);
    await repository.Add([Play(yesterday, 40, skipped: true), Play(other, 20)]);

    using var context = Context();
    var row = await context.StatsRecordDaily.SingleAsync(s => s.RecordId == yesterday, TestContext.Current.CancellationToken);
    Assert.Equal((2, 1, 1, 70L), (row.Plays, row.CompletedPlays, row.Skips, row.ListenedSeconds));
    var hour = await context.StatsHourly.SingleAsync(TestContext.Current.CancellationToken);
    Assert.Equal((3, 90L, 1), (hour.Plays, hour.ListenedSeconds, hour.Listeners));
  }

  [Fact]
  public async Task SetListeners_KeepsTheHigherCount()
  {
    RequireDatabase();
    await repository.SetListeners([new ListenerCount(Noon, 3, Day, 5)]);
    await repository.SetListeners([new ListenerCount(Noon, 2, Day, 7)]);

    using var context = Context();
    Assert.Equal(3, (await context.StatsHourly.SingleAsync(TestContext.Current.CancellationToken)).Listeners);
    Assert.Equal(7, (await context.StatsDaily.SingleAsync(TestContext.Current.CancellationToken)).ActiveListeners);
  }

  [Fact]
  public async Task Summary_ComparesWithThePreviousPeriod()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60, completed: true), Play(other, 30, Noon.AddDays(-7))]);
    await repository.SetListeners([new ListenerCount(Noon, 2, Day, 2)]);

    var summary = evaluation.Summary(Days(Day.AddDays(-6), Day));

    Assert.Equal((1L, 1L, 60L, 1, 3), (summary.Current.Plays, summary.Current.CompletedPlays, summary.Current.ListenedSeconds, summary.Current.DistinctRecords, summary.Current.CatalogueRecords));
    Assert.Equal(2, summary.Current.AverageActiveListeners);
    Assert.Equal((1L, 30L), (summary.Previous.Plays, summary.Previous.ListenedSeconds));
  }

  [Fact]
  public async Task Top_GroupsByDimensionAndRanksByMetric()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 30), Play(yesterday, 30), Play(yesterdayLive, 200), Play(other, 100)]);
    var period = Days(Day, Day);

    var byPlays = evaluation.Top(period, StatisticsDimension.Record, StatisticsMetric.Plays, 10);
    Assert.Equal([yesterday, yesterdayLive, other], byPlays.Select(i => i.Id!.Value));
    Assert.Equal("Band", byPlays[0].Detail);

    var byTime = evaluation.Top(period, StatisticsDimension.Record, StatisticsMetric.Time, 1);
    Assert.Equal(yesterdayLive, Assert.Single(byTime).Id);

    var genre = Assert.Single(evaluation.Top(period, StatisticsDimension.Genre, StatisticsMetric.Plays, 10));
    Assert.Equal(("Rock", 4L), (genre.Name, genre.Plays));

    var titles = evaluation.Top(period, StatisticsDimension.TitleGroup, StatisticsMetric.Plays, 10);
    Assert.Equal(("Yesterday", 3L, 2), (titles[0].Name, titles[0].Plays, titles[0].Variants));
    Assert.Null(titles[0].Id);
  }

  [Fact]
  public async Task Top_CollectsDeletedRecords()
  {
    RequireDatabase();
    var deleted = Guid.NewGuid();
    using (var context = Context())
    {
      context.StatsRecordDaily.Add(new StatsRecordDaily { Day = Day, RecordId = deleted, Plays = 5, ListenedSeconds = 50 });
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var top = Assert.Single(evaluation.Top(Days(Day, Day), StatisticsDimension.Record, StatisticsMetric.Plays, 10));
    Assert.Equal((null, null, 5L), (top.Id, top.Name, top.Plays));
  }

  [Fact]
  public async Task Top_RanksBySkipRateWithEnoughPlays()
  {
    RequireDatabase();
    await repository.Add([
      .. Enumerable.Range(0, 5).Select(i => Play(yesterday, 30, skipped: i < 3, completed: i >= 3)),
      .. Enumerable.Range(0, 5).Select(i => Play(other, 30, skipped: i < 1)),
      Play(yesterdayLive, 30, skipped: true),
    ]);

    var top = evaluation.Top(Days(Day, Day), StatisticsDimension.Record, StatisticsMetric.SkipRate, 10);

    Assert.Equal([yesterday, other], top.Select(i => i.Id!.Value));
    Assert.Equal((5L, 2L, 3L), (top[0].Plays, top[0].CompletedPlays, top[0].Skips));
  }

  [Fact]
  public async Task Trends_ComparesPlaysWithThePeriodBefore()
  {
    RequireDatabase();
    var weekBefore = Noon.AddDays(-7);
    await repository.Add([Play(other, 30, weekBefore), Play(other, 30, weekBefore), Play(other, 30, weekBefore), Play(yesterday, 30), Play(yesterday, 30), Play(other, 30)]);

    var trends = evaluation.Trends(Days(Day.AddDays(-6), Day), StatisticsDimension.Record, 5);

    var rising = Assert.Single(trends.Rising);
    Assert.Equal((yesterday, 2L, 0L), (rising.Id!.Value, rising.Plays, rising.PreviousPlays));
    var falling = Assert.Single(trends.Falling);
    Assert.Equal((other, 1L, 3L), (falling.Id!.Value, falling.Plays, falling.PreviousPlays));
  }

  [Fact]
  public async Task Discovered_ReturnsRecordsNotPlayedBefore()
  {
    RequireDatabase();
    await repository.Add([Play(other, 30, Noon.AddDays(-7)), Play(other, 30), Play(yesterday, 30), Play(yesterday, 30)]);
    var period = Days(Day.AddDays(-6), Day);

    var discovered = Assert.Single(evaluation.Discovered(period, 10));
    var summary = evaluation.Summary(period);

    Assert.Equal((yesterday, 2L), (discovered.Id!.Value, discovered.Plays));
    Assert.Equal((1, 3L), (summary.Current.DiscoveredRecords, summary.Current.TopTenPlays));
    Assert.Null(summary.Previous.DiscoveredRecords);
    Assert.Empty(evaluation.Discovered(Days(Day.AddDays(-7), Day), 10));
  }

  [Fact]
  public async Task Discovered_CountsOnlyExistingRecords()
  {
    RequireDatabase();
    await repository.Add([Play(other, 30, Noon.AddDays(-7)), Play(yesterday, 30)]);
    using (var context = Context())
    {
      context.StatsRecordDaily.Add(new StatsRecordDaily { Day = Day, RecordId = Guid.NewGuid(), Plays = 1, ListenedSeconds = 30 });
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var period = Days(Day.AddDays(-6), Day);

    Assert.Equal(yesterday, Assert.Single(evaluation.Discovered(period, 10)).Id);
    Assert.Equal(1, evaluation.Summary(period).Current.DiscoveredRecords);
  }

  [Fact]
  public async Task Discovered_KnowsRecordsOfDeletedDaysOfARolledUpYear()
  {
    RequireDatabase();
    await repository.Add([Play(other, 30, new DateTime(2025, 2, 1, 12, 0, 0, DateTimeKind.Utc)), Play(other, 30), Play(yesterday, 30)]);
    await repository.Rollup(2025);
    await repository.Cleanup(new DateOnly(2025, 3, 1), 2020);
    var period = Days(new DateOnly(2025, 6, 1), new DateOnly(2025, 6, 30));

    Assert.Equal(yesterday, Assert.Single(evaluation.Discovered(period, 10)).Id);
    Assert.Equal(1, evaluation.Summary(period).Current.DiscoveredRecords);
    Assert.Null(evaluation.Summary(Years(2025, 2025)).Current.DiscoveredRecords);
  }

  [Fact]
  public async Task GenreTrend_SumsGenresPerWeek()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 30)]);
    using (var context = Context())
    {
      context.StatsRecordDaily.Add(new StatsRecordDaily { Day = Day, RecordId = Guid.NewGuid(), Plays = 1, ListenedSeconds = 30 });
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var trend = evaluation.GenreTrend(Days(Day.AddDays(-6), Day), 5);

    Assert.Equal([new DateOnly(2025, 6, 2), new DateOnly(2025, 6, 9)], trend.Buckets);
    Assert.Equal([0L, 2L], trend.Totals);
    var genre = Assert.Single(trend.Genres);
    Assert.Equal("Rock", genre.Name);
    Assert.Equal([0L, 1L], genre.Plays);
    Assert.Equal([new DateOnly(2025, 1, 1)], evaluation.GenreTrend(Years(2025, 2025), 5).Buckets);
  }

  [Fact]
  public async Task SetLivestreamListeners_KeepsTheHigherCountApartFromTheListeners()
  {
    RequireDatabase();
    await repository.SetListeners([new ListenerCount(Noon, 3, Day, 5)]);
    await repository.SetLivestreamListeners([new ListenerCount(Noon, 2, Day, 4)]);
    await repository.SetLivestreamListeners([new ListenerCount(Noon, 1, Day, 6)]);

    using var context = Context();
    var hour = await context.StatsHourly.SingleAsync(TestContext.Current.CancellationToken);
    var day = await context.StatsDaily.SingleAsync(TestContext.Current.CancellationToken);
    Assert.Equal((3, 2), (hour.Listeners, hour.LivestreamListeners));
    Assert.Equal((5, 6), (day.ActiveListeners, day.LivestreamListeners));
  }

  [Fact]
  public async Task Heatmap_AveragesLivestreamListenersOfHoursAndDaysWithLivestreamListeners()
  {
    RequireDatabase();
    await repository.SetLivestreamListeners([new ListenerCount(Noon, 4, Day, 6), new ListenerCount(Noon.AddDays(7), 2, Day.AddDays(7), 2)]);
    var twoWeeks = Days(Day, Day.AddDays(13));

    var hour = Assert.Single(evaluation.Heatmap(twoWeeks, HeatmapLayout.WeekdayHour, 120));
    var month = Assert.Single(evaluation.Heatmap(twoWeeks, HeatmapLayout.MonthWeekday, 0));

    Assert.Equal(((int)DayOfWeek.Wednesday, 14, 0L, 0d, 3d), (hour.Row, hour.Column, hour.Plays, hour.AverageListeners, hour.AverageLivestreamListeners));
    Assert.Equal((0d, 4d), (month.AverageListeners, month.AverageLivestreamListeners));
  }

  [Fact]
  public async Task Heatmap_ShiftsHoursToTheViewersTimeZone()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60)]);
    await repository.SetListeners([new ListenerCount(Noon, 4, Day, 4)]);

    var cell = Assert.Single(evaluation.Heatmap(Days(Day, Day), HeatmapLayout.WeekdayHour, 120));

    Assert.Equal(((int)DayOfWeek.Wednesday, 14, 1L, 4d), (cell.Row, cell.Column, cell.Plays, cell.AverageListeners));
  }

  [Fact]
  public async Task Heatmap_AveragesListenersOfHoursAndDaysWithListening()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60)]);
    await repository.SetListeners([new ListenerCount(Noon, 1, Day, 1)]);
    var twoWeeks = Days(Day.AddDays(-7), Day);

    var hour = Assert.Single(evaluation.Heatmap(twoWeeks, HeatmapLayout.WeekdayHour, 0));
    var month = Assert.Single(evaluation.Heatmap(twoWeeks, HeatmapLayout.MonthWeekday, 0));

    Assert.Equal((1L, 1d), (hour.Plays, hour.AverageListeners));
    Assert.Equal((1L, 1d), (month.Plays, month.AverageListeners));
  }

  [Fact]
  public async Task Rollup_KeepsTheResultsOfTheDailyCounters()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60), Play(other, 30, Noon.AddMonths(1))]);
    await repository.SetListeners([new ListenerCount(Noon, 2, Day, 2)]);
    await repository.SetLivestreamListeners([new ListenerCount(Noon, 1, Day, 3), new ListenerCount(Noon.AddDays(1), 1, Day.AddDays(1), 1)]);
    var period = Years(2025, 2025);
    var top = evaluation.Top(period, StatisticsDimension.Record, StatisticsMetric.Plays, 10);
    var timeline = evaluation.Timeline(period);
    var monthHeatmap = evaluation.Heatmap(period, HeatmapLayout.YearMonth, 0);
    var hourHeatmap = evaluation.Heatmap(period, HeatmapLayout.WeekdayHour, 60);
    var summary = evaluation.Summary(period);

    Assert.Equal(1, await repository.Rollup(2025));
    Assert.Equal(0, await repository.Rollup(2025));
    await repository.Cleanup(new DateOnly(2026, 6, 1), 2020);

    using (var context = Context())
    {
      Assert.Empty(context.StatsRecordDaily);
      Assert.Empty(context.StatsHourly);
      Assert.Equal(2, context.StatsRecordYearly.Count());
    }

    Assert.Equivalent(top, evaluation.Top(period, StatisticsDimension.Record, StatisticsMetric.Plays, 10));
    Assert.Equivalent(monthHeatmap, evaluation.Heatmap(period, HeatmapLayout.YearMonth, 0));
    Assert.Equivalent(hourHeatmap, evaluation.Heatmap(period, HeatmapLayout.WeekdayHour, 60));
    Assert.Equivalent(summary, evaluation.Summary(period));
    Assert.Equivalent(timeline, evaluation.Timeline(period));
    Assert.Equal(2d, Assert.Single(timeline).LivestreamListeners);
    Assert.Equal((null, 2025), evaluation.Range());

    await repository.Cleanup(new DateOnly(2026, 6, 1), 2026);
    Assert.Empty(evaluation.Top(period, StatisticsDimension.Record, StatisticsMetric.Plays, 10));
  }

  private LivestreamHourCounts Hour(DateTime hourUtc, int minutes, int listeners, int fallback, int clients = 0) =>
    new(hourUtc, livestream)
    {
      EnabledMinutes = minutes,
      OnlineMinutes = minutes - 10,
      ListenerMinutes = (minutes - 10) * listeners,
      FallbackMinutes = (minutes - 10) * fallback,
      PeakListeners = listeners,
      Clients = clients,
    };

  [Fact]
  public async Task Livestreams_SumsTheHoursAndKeepsThePeakAndTheClients()
  {
    RequireDatabase();
    await repository.AddLivestreamUsage([Hour(Noon, 30, 4, 1, 3)], [new LivestreamDayClients(Day, livestream, 3)]);
    await repository.AddLivestreamUsage([Hour(Noon, 30, 2, 0, 2), Hour(Noon.AddHours(1), 60, 1, 1, 1)], [new LivestreamDayClients(Day, livestream, 2)]);

    var usage = Assert.Single(evaluation.Livestreams(Days(Day, Day)));

    Assert.Equal(("Radio", 4, 3.0), (usage.Name, usage.PeakListeners, usage.AverageClientsPerDay));
    Assert.Equal((20 * 4 + 20 * 2 + 50) / 90.0, usage.AverageListeners, 6);
    Assert.Equal((20 + 50) / 170.0, usage.FallbackShare, 6);
    Assert.Equal(170 / 3.0, usage.AverageMinutesPerClient, 6);
    Assert.Equal(90 / 120.0, usage.Availability, 6);
    Assert.Equal([(Noon, 4, 3), (Noon.AddHours(1), 1, 1)], usage.Points.Select(p => (p.StartUtc, p.PeakListeners, p.Clients)));
    Assert.Equal(3, Assert.Single(Assert.Single(evaluation.Livestreams(Days(Day, Day.AddDays(6)))).Points).Clients);
    Assert.Equal(170 * 60L, evaluation.Summary(Days(Day, Day)).Current.LivestreamSeconds);
  }

  [Fact]
  public async Task Rollup_KeepsTheUsageOfLivestreams()
  {
    RequireDatabase();
    await repository.AddLivestreamUsage(
      [Hour(Noon, 30, 4, 1, 3), Hour(Noon.AddMonths(1), 60, 1, 1, 1)],
      [new LivestreamDayClients(Day, livestream, 3), new LivestreamDayClients(Day.AddMonths(1), livestream, 1)]);
    var period = Years(2025, 2025);
    var before = evaluation.Livestreams(period);

    Assert.Equal(1, await repository.Rollup(2025));
    await repository.Cleanup(new DateOnly(2026, 6, 1), 2020);

    using (var context = Context())
    {
      Assert.Empty(context.StatsLivestreamHourly);
      Assert.Empty(context.StatsLivestreamDaily);
    }

    Assert.Equivalent(before, evaluation.Livestreams(period));
    Assert.Equal((4, 2.0), (Assert.Single(before).PeakListeners, before[0].AverageClientsPerDay));
    Assert.Equal((20 * 4 + 50) * 60L, evaluation.Summary(period).Current.LivestreamSeconds);
  }

  [Fact]
  public async Task Cleanup_KeepsDailyCountersOfYearsNotRolledUp()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60)]);

    await repository.Cleanup(new DateOnly(2026, 1, 1), 2020);

    Assert.Equal((Day, 2025), evaluation.Range());
  }

  [Fact]
  public async Task Timeline_ReturnsDaysAndYears()
  {
    RequireDatabase();
    await repository.Add([Play(yesterday, 60), Play(other, 30, Noon.AddDays(2))]);

    await repository.SetLivestreamListeners([new ListenerCount(Noon.AddDays(4), 2, Day.AddDays(4), 3)]);

    var days = evaluation.Timeline(Days(Day, Day.AddDays(5)));
    Assert.Equal([Day, Day.AddDays(2), Day.AddDays(4)], days.Select(d => d.Date));
    Assert.Equal([0d, 0d, 3d], days.Select(d => d.LivestreamListeners));

    var year = Assert.Single(evaluation.Timeline(Years(2024, 2025)));
    Assert.Equal((new DateOnly(2025, 1, 1), 2L, 90L, 3d), (year.Date, year.Plays, year.ListenedSeconds, year.LivestreamListeners));
  }

  [Fact]
  public async Task Unplayed_ReturnsRecordsWithoutPlaysNewestFirst()
  {
    RequireDatabase();
    await repository.Add([Play(yesterdayLive, 60)]);

    var unplayed = evaluation.Unplayed(Days(Day, Day), 0, 10);

    Assert.Equal(2, unplayed.TotalCount);
    Assert.Equal([other, yesterday], unplayed.Items.Select(r => r.RecordId));
  }
}
