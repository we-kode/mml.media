using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Number of different listeners of an hour and of the day the hour belongs to.
/// </summary>
/// <param name="HourUtc">Start of the hour in UTC.</param>
/// <param name="HourListeners">Listeners of the hour.</param>
/// <param name="Day">Day in the time zone of the server.</param>
/// <param name="DayListeners">Listeners of the day counted so far.</param>
public record ListenerCount(DateTime HourUtc, int HourListeners, DateOnly Day, int DayListeners);
