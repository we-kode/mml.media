using Media.Application.Models.Livestreaming;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Encrypts and decrypts the credentials of livestream sources.
/// </summary>
public interface ILivestreamSecretProtector
{
  /// <summary>
  /// Encrypts the credentials.
  /// </summary>
  /// <param name="secret">The credentials to encrypt.</param>
  /// <returns>The encrypted credentials.</returns>
  string Protect(LivestreamSecret secret);

  /// <summary>
  /// Decrypts credentials encrypted with <see cref="Protect"/>.
  /// </summary>
  /// <param name="protectedSecret">The encrypted credentials.</param>
  /// <returns>The credentials or null, if they can not be decrypted, e.g. because the key is lost.</returns>
  LivestreamSecret? Unprotect(string protectedSecret);
}
