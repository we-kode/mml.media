using Media.Application.Models.Library;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Public information of a channel of a channel server.
/// </summary>
/// <param name="Id">Id of the channel.</param>
/// <param name="Name">Name of the channel.</param>
/// <param name="Language">Language of the channel.</param>
/// <param name="Live">Whether the channel sends at the moment.</param>
public record LivestreamChannel(string Id, string Name, string? Language, bool Live);
