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

  private const string Algorithm = "pbkdf2-sha512";
  private const int Iterations = 210_000;
  private const int SaltSize = 16;
  private const int HashSize = 64;

  /// <summary>
  /// Generates a random password with 192 bits.
  /// </summary>
  /// <returns>The password, which only contains letters, digits, '-' and '_'.</returns>
  public static string Generate() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');

  /// <summary>
  /// Hashes the password with a random salt.
  /// </summary>
  /// <param name="password">The password to hash.</param>
  /// <returns>The hash including algorithm, iterations and salt.</returns>
  public static string Hash(string password)
  {
    var salt = RandomNumberGenerator.GetBytes(SaltSize);
    var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA512, HashSize);
    return $"{Algorithm}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
  }

  /// <summary>
  /// Checks the password against a hash created with <see cref="Hash"/> in constant time.
  /// </summary>
  /// <param name="password">The password to check.</param>
  /// <param name="storedHash">The stored hash.</param>
  /// <returns>True, if the password matches the hash.</returns>
  public static bool Verify(string? password, string? storedHash)
  {
    var parts = storedHash?.Split('$');
    if (string.IsNullOrEmpty(password) || parts is not [Algorithm, var iterationText, var saltText, var hashText]
      || !int.TryParse(iterationText, out var iterations) || iterations < 1 || iterations > 10 * Iterations)
    {
      return false;
    }

    try
    {
      var expected = Convert.FromBase64String(hashText);
      var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), Convert.FromBase64String(saltText), iterations, HashAlgorithmName.SHA512, expected.Length);
      return expected.Length == HashSize && CryptographicOperations.FixedTimeEquals(actual, expected);
    }
    catch (FormatException)
    {
      return false;
    }
  }
}
