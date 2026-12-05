using Media.Application.Types;

namespace Media.Application.Models;

/// <summary>
/// Current state of a livestream.
/// </summary>
/// <param name="State">Whether the livestream is stopped, offline, online, on standby or has an error.</param>
/// <param name="Readers">Number of connected listeners.</param>
public record LivestreamStatus(LivestreamState State, int Readers);
