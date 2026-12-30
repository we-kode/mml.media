using Media.Application.Extensions;
using System;
using System.Security.Cryptography;
using System.Text;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Credentials, with which Media calls the api of MediaMTX and its own publishers send or read a path.
/// They are created randomly on every start and never leave the service, because MediaMTX asks Media to authenticate them.
/// </summary>
public class MediaMtxCredentials
{
  /// <summary>
  /// User name of the api calls of Media.
  /// </summary>
  public const string ApiUser = "mml-api";

  /// <summary>
  /// User name of the publishers and readers of Media, e.g. the capture of sound cards.
  /// </summary>
  public const string InternalUser = "mml-internal";

  private readonly byte[] key = RandomNumberGenerator.GetBytes(32);

  /// <summary>
  /// Password of the api calls of Media.
  /// </summary>
  public string ApiPassword { get; } = LivestreamPushSecret.Generate();

  /// <summary>
  /// Password of the publishers and readers of Media for one path. It is valid for this path only.
  /// </summary>
  /// <param name="path">Name of the path.</param>
  /// <returns>The password of the path.</returns>
  public string PathPassword(string path) =>
    Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(path))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

  /// <summary>
  /// Returns the internal RTSP address of a path with the credentials of the path.
  /// </summary>
  /// <param name="rtspUrl">Internal RTSP address of MediaMTX, e.g. rtsp://wekode.mml.mediamtx:8554.</param>
  /// <param name="path">Name of the path.</param>
  /// <returns>The address, which Media's own publishers and readers use.</returns>
  public string InternalUrl(string rtspUrl, string path) =>
    $"{rtspUrl.TrimEnd('/').Replace("rtsp://", $"rtsp://{InternalUser}:{PathPassword(path)}@", StringComparison.Ordinal)}/{path}";

  /// <summary>
  /// Checks the credentials of an api call.
  /// </summary>
  /// <param name="user">The sent user name.</param>
  /// <param name="password">The sent password.</param>
  /// <returns>True, if the credentials belong to Media.</returns>
  public bool IsApi(string? user, string? password) => user == ApiUser && Matches(password, ApiPassword);

  /// <summary>
  /// Checks the credentials of an internal publisher or reader for a path.
  /// </summary>
  /// <param name="user">The sent user name.</param>
  /// <param name="password">The sent password.</param>
  /// <param name="path">The requested path.</param>
  /// <returns>True, if the credentials belong to Media and the path.</returns>
  public bool IsInternal(string? user, string? password, string path) => user == InternalUser && Matches(password, PathPassword(path));

  private static bool Matches(string? actual, string expected) =>
    actual != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expected));
}
