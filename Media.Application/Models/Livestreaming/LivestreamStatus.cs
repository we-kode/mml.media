using Media.Application.Types.Livestreaming;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Current state of a livestream.
/// </summary>
/// <param name="State">Whether the livestream is stopped, connecting, online, on standby, lost its source, offline or has an error.</param>
/// <param name="Listeners">Number of connected listeners.</param>
/// <param name="FallbackListeners">Number of listeners, who play with HLS instead of WebRTC.</param>
public record LivestreamStatus(LivestreamState State, int Listeners, int FallbackListeners);
