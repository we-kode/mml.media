namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Loudness of a livestream for its visualization, every value between 0 (silence or below -60 dBFS) and 1 (full scale).
/// </summary>
/// <param name="Level">Loudness of the whole signal.</param>
/// <param name="Bands">Loudness of 8 logarithmic frequency bands from 90 Hz to 8 kHz, lowest first.</param>
public record LivestreamLevel(float Level, float[] Bands);
