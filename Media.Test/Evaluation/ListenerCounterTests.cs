using Media.API.Services.Evaluation;
using Media.Application.Constants.Evaluation;
using System;
using Xunit;

namespace Media.Test.Evaluation;

public class ListenerCounterTests
{
  private static readonly DateTime Noon = new(2026, 6, 10, 12, 5, 0, DateTimeKind.Utc);
  private static readonly DateTime NoonHour = new(2026, 6, 10, 12, 0, 0, DateTimeKind.Utc);

  [Fact]
  public void Counts_CountsEachClientOncePerHour()
  {
    var counter = new ListenerCounter();
    counter.Add("a", Noon);
    counter.Add("a", Noon.AddMinutes(10));
    counter.Add("b", Noon.AddMinutes(20));

    var count = Assert.Single(counter.Counts(Noon.AddMinutes(30)));
    Assert.Equal(NoonHour, count.HourUtc);
    Assert.Equal(2, count.HourListeners);
    Assert.Equal(2, count.DayListeners);
  }

  [Fact]
  public void Counts_CountsLateReportedPlaysInTheHourTheyStarted()
  {
    var counter = new ListenerCounter();
    counter.Add("a", Noon.AddHours(1));
    counter.Counts(Noon.AddHours(1));

    counter.Add("b", Noon);

    var count = Assert.Single(counter.Counts(Noon.AddHours(2)));
    Assert.Equal((NoonHour, 1, 2), (count.HourUtc, count.HourListeners, count.DayListeners));
  }

  [Fact]
  public void Counts_ReturnsOnlyChangedHours()
  {
    var counter = new ListenerCounter();
    counter.Add("a", Noon);
    Assert.Single(counter.Counts(Noon));

    counter.Add("a", Noon.AddMinutes(5));
    Assert.Empty(counter.Counts(Noon.AddMinutes(10)));
  }

  [Fact]
  public void Counts_ForgetsOldHours()
  {
    var counter = new ListenerCounter();
    counter.Add("a", Noon);
    counter.Counts(Noon.AddHours(StatisticsLimits.ListenerKeepHours + 1));

    counter.Add("a", Noon);

    Assert.Equal(1, Assert.Single(counter.Counts(Noon.AddHours(1))).HourListeners);
  }

  [Fact]
  public void Counts_CountsEachDayOnItsOwn()
  {
    var counter = new ListenerCounter();
    counter.Add("a", Noon);
    counter.Add("a", Noon.AddDays(1));

    var counts = counter.Counts(Noon.AddDays(1));
    Assert.Equal(2, counts.Count);
    Assert.Equal(1, counts[^1].DayListeners);
    Assert.NotEqual(counts[0].Day, counts[^1].Day);
  }
}
