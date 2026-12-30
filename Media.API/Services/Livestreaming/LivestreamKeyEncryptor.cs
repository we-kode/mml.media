using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Encrypts the data protection keys of livestream credentials with AES-GCM and a key derived from the secret
/// <c>LIVESTREAM_KEY_SECRET</c>, before they are stored in the keys folder. Without configured secret one is created on the first start.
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
        $"The secret of {SecretEnv}_FILE is shorter than {MinSecretLength} characters. The secret encrypts the keys of the credentials of livestream sources. "
        + "Create it, e.g. with 'openssl rand -base64 32 > livestream.secret', or remove LIVESTREAM_KEY_SECRET_FILE from the .env file to let the service create one. See the setup of the media service in the documentation.");
    }

    key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32, info: KeyInfo);
  }

  /// <summary>
  /// Returns the configured secret or the secret created on the first start. The created secret is stored in its own file,
  /// which must be in another folder than the keys and can only be read by the service.
  /// </summary>
  /// <param name="configured">The secret of LIVESTREAM_KEY_SECRET_FILE or null, if none is configured.</param>
  /// <param name="generatedPath">The file of the created secret.</param>
  /// <returns>The secret.</returns>
  /// <exception cref="InvalidOperationException">If no secret is configured and the folder of the created secret does not exist or is not writable.</exception>
  public static string LoadSecret(string? configured, string generatedPath)
  {
    if (!string.IsNullOrEmpty(configured))
    {
      return configured;
    }

    if (File.Exists(generatedPath) && File.ReadAllText(generatedPath).Trim() is { Length: > 0 } stored)
    {
      return stored;
    }

    var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    try
    {
      var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
      if (!OperatingSystem.IsWindows())
      {
        options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
      }

      using var writer = new StreamWriter(generatedPath, options);
      writer.Write(secret);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new InvalidOperationException(
        $"No {SecretEnv}_FILE is configured and the secret can not be created in '{generatedPath}': {e.Message} "
        + "Mount a folder writable by the service user there or set LIVESTREAM_KEY_SECRET_FILE. See the setup of the media service in the documentation.", e);
    }

    Console.WriteLine($"Created the secret of the livestream credentials in '{generatedPath}'. Back up this folder separated from MEDIA_SECRETS_PATH and the database.");
    return secret;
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
