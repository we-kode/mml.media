namespace Media.Application.Constants.Livestreaming;

/// <summary>
/// Error codes of livestream operations, which the admin app shows as text.
/// </summary>
public static class LivestreamErrors
{
  /// <summary>
  /// The url is missing, no absolute url or uses a scheme the source type does not support.
  /// </summary>
  public const string InvalidUrl = "INVALID_URL";

  /// <summary>
  /// The url points to the server itself or to an internal service.
  /// </summary>
  public const string ForbiddenHost = "FORBIDDEN_HOST";

  /// <summary>
  /// The name of the sound card is missing or invalid.
  /// </summary>
  public const string InvalidDevice = "INVALID_DEVICE";

  /// <summary>
  /// The inputs are not one or two different inputs between 1 and 64.
  /// </summary>
  public const string InvalidInputs = "INVALID_INPUTS";

  /// <summary>
  /// The channel of the channel server is missing or invalid.
  /// </summary>
  public const string InvalidChannel = "INVALID_CHANNEL";

  /// <summary>
  /// The channel server does not list the chosen channel.
  /// </summary>
  public const string UnknownChannel = "UNKNOWN_CHANNEL";

  /// <summary>
  /// The header or query name for the token is invalid or both are set.
  /// </summary>
  public const string InvalidTokenName = "INVALID_TOKEN_NAME";

  /// <summary>
  /// The sound card is not passed into the container.
  /// </summary>
  public const string UnknownDevice = "UNKNOWN_DEVICE";

  /// <summary>
  /// The source can not be checked in advance, e.g. a SRT source, a virtual sound card or an encoder sending to MML.
  /// </summary>
  public const string NotTestable = "NOT_TESTABLE";

  /// <summary>
  /// The source type does not receive from encoders.
  /// </summary>
  public const string NoPushSource = "NO_PUSH_SOURCE";

  /// <summary>
  /// The source could not be reached.
  /// </summary>
  public const string SourceUnreachable = "SOURCE_UNREACHABLE";

  /// <summary>
  /// The source rejected the credentials.
  /// </summary>
  public const string SourceUnauthorized = "SOURCE_UNAUTHORIZED";

  /// <summary>
  /// The source answered with an unexpected response.
  /// </summary>
  public const string InvalidResponse = "INVALID_RESPONSE";
}
