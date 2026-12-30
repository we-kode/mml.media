namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Result of the test of a livestream source.
/// </summary>
/// <param name="Code">Null, if the source works, otherwise an error code of <see cref="Constants.Livestreaming.LivestreamErrors"/>.</param>
/// <param name="Reason">Detail of the error of <see cref="Constants.Livestreaming.LivestreamTestReasons"/> or null, if unknown.</param>
/// <param name="Status">Http status, which the source answered with, for <see cref="Constants.Livestreaming.LivestreamTestReasons.HttpError"/>.</param>
/// <param name="ContentType">Content type, which the source sent, for an unsupported format.</param>
public record LivestreamTestResult(string? Code, string? Reason = null, int? Status = null, string? ContentType = null)
{
  /// <summary>
  /// Result of a working source.
  /// </summary>
  public static readonly LivestreamTestResult Ok = new((string?)null);
}
