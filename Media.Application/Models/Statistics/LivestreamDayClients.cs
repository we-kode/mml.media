using System;

namespace Media.Application.Models.Statistics;

/// <summary>
/// Number of different clients, which listened to a livestream on one day.
/// </summary>
/// <param name="Day">Day in the time zone of the server.</param>
/// <param name="LivestreamId">Id of the livestream.</param>
/// <param name="Clients">Number of different clients.</param>
public record LivestreamDayClients(DateOnly Day, Guid LivestreamId, int Clients);
