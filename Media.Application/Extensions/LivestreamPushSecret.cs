using System;
using System.Security.Cryptography;
using System.Text;

namespace Media.Application.Extensions;

/// <summary>
/// Generates, hashes and verifies the credentials, which encoders use to send to a livestream.
/// </summary>
public static class LivestreamPushSecret
{
  /// <summary>
  /// User name of the credentials for sending. Icecast encoders send it fixed, RTMP, SRT and RTSP encoders send it with the password.
  /// </summary>
  public const string Username = "source";

  private const string Algorithm = "sha256";

  /// <summary>
  /// Generates a random password with 192 bits.
  /// </summary>
  /// <returns>The password, which only contains letters, digits, '-' and '_'.</returns>
  public static string Generate() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');

  /// <summary>
  /// Hashes the password. A fast hash is sufficient, because the passwords are random with 192 bits and can not be guessed,
  /// and it keeps the check of every attempt to send cheap.
  /// </summary>
  /// <param name="password">The password to hash.</param>
  /// <returns>The hash including the algorithm.</returns>
  public static string Hash(string password) => $"{Algorithm}${Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password)))}";

  /// <summary>
  /// Checks the password against a hash created with <see cref="Hash"/> in constant time.
  /// </summary>
  /// <param name="password">The password to check.</param>
  /// <param name="storedHash">The stored hash.</param>
  /// <returns>True, if the password matches the hash.</returns>
  public static bool Verify(string? password, string? storedHash)
  {
    if (string.IsNullOrEmpty(password) || storedHash?.Split('$') is not [Algorithm, var hashText])
    {
      return false;
    }

    try
    {
      return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(password)), Convert.FromBase64String(hashText));
    }
    catch (FormatException)
    {
      return false;
    }
  }
}
