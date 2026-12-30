namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Ports, at which MediaMTX receives encoders.
/// </summary>
/// <param name="Rtmp">Port for RTMP or null, if RTMP is switched off.</param>
/// <param name="Srt">Port for SRT or null, if SRT is switched off.</param>
public record MediaMtxIngestPorts(int? Rtmp, int? Srt);
