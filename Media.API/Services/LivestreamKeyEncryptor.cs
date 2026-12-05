using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Media.API.Services;

/// <summary>
/// Encrypts the data protection keys of livestream credentials with AES-GCM and a key derived from the secret
/// <c>LIVESTREAM_KEY_SECRET</c>, before they are stored in the keys folder. The secret is required, the service does not start without it.
/// </summary>
public class LivestreamKeyEncryptor : IXmlEncryptor, IXmlDecryptor
{
  /// <summary>
  /// Name of the environment variable of the secret. <c>LIVESTREAM_KEY_SECRET_FILE</c> contains the path of a file with the secret.
  /// </summary>
  public const string SecretEnv = "LIVESTREAM_KEY_SECRET";

  /// <summary>
  /// Shortest accepted secret.
  /// </summary>
  public const int MinSecretLength = 16;

  private const int NonceSize = 12;
  private const int TagSize = 16;
  private static readonly byte[] KeyInfo = Encoding.UTF8.GetBytes("mml.media.livestream-keys.v1");
  private readonly byte[] key;

  /// <summary>
  /// Creates the encryptor with the secret.
  /// </summary>
  /// <param name="secret">The configured secret.</param>
  /// <exception cref="InvalidOperationException">If the secret is missing or shorter than <see cref="MinSecretLength"/>.</exception>
  public LivestreamKeyEncryptor(string? secret)
  {
    if (secret == null || secret.Length < MinSecretLength)
    {
      throw new InvalidOperationException(
        $"{SecretEnv}_FILE is not configured or its secret is shorter than {MinSecretLength} characters. The secret encrypts the keys of the credentials of livestream sources and is required. "
        + "Create it, e.g. with 'openssl rand -base64 32 > livestream.secret', and set LIVESTREAM_KEY_SECRET_FILE in the .env file. See the setup of the media service in the documentation.");
    }

    key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32, info: KeyInfo);
  }

  /// <summary>
  /// Creates the decryptor, which uses the registered encryptor. Used by data protection to read stored keys.
  /// </summary>
  /// <param name="services">The services of the application.</param>
  public LivestreamKeyEncryptor(IServiceProvider services)
  {
    key = services.GetRequiredService<LivestreamKeyEncryptor>().key;
  }

  public EncryptedXmlInfo Encrypt(XElement plaintextElement)
  {
    var plain = Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting));
    var data = new byte[NonceSize + TagSize + plain.Length];
    var nonce = data.AsSpan(0, NonceSize);
    RandomNumberGenerator.Fill(nonce);
    using var aes = new AesGcm(key, TagSize);
    aes.Encrypt(nonce, plain, data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize));
    return new EncryptedXmlInfo(new XElement("encryptedKey", new XAttribute("version", 1), Convert.ToBase64String(data)), typeof(LivestreamKeyEncryptor));
  }

  public XElement Decrypt(XElement encryptedElement)
  {
    var data = Convert.FromBase64String(encryptedElement.Value);
    if (data.Length < NonceSize + TagSize)
    {
      throw new CryptographicException("The stored key is invalid.");
    }

    var plain = new byte[data.Length - NonceSize - TagSize];
    using var aes = new AesGcm(key, TagSize);
    aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);
    return XElement.Parse(Encoding.UTF8.GetString(plain));
  }
}
