using Media.API.Services.Livestreaming;
using Media.Application.Extensions;
using Media.Application.Models.Livestreaming;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using Xunit;

namespace Media.Test.Livestreaming;

public class LivestreamSecretTests
{
  private readonly LivestreamSecretProtector protector = new(new EphemeralDataProtectionProvider());

  [Fact]
  public void Protect_EncryptsAndDecryptsAllFields()
  {
    var protectedSecret = protector.Protect(new LivestreamSecret { Username = "user", Password = "password", Token = "token" });

    Assert.DoesNotContain("password", protectedSecret);
    var secret = protector.Unprotect(protectedSecret)!;
    Assert.Equal(("user", "password", "token"), (secret.Username, secret.Password, secret.Token));
  }

  [Fact]
  public void Unprotect_WithLostKeyOrChangedValue_ReturnsNull()
  {
    var protectedSecret = protector.Protect(new LivestreamSecret { Password = "password" });

    Assert.Null(new LivestreamSecretProtector(new EphemeralDataProtectionProvider()).Unprotect(protectedSecret));
    Assert.Null(protector.Unprotect(protectedSecret[..^4] + "AAAA"));
    Assert.Null(protector.Unprotect("no secret"));
  }

  private static LivestreamSecretProtector FileProtector(string folder, string? secret)
  {
    var keyEncryptor = new LivestreamKeyEncryptor(secret);
    var services = new ServiceCollection();
    services.AddSingleton(keyEncryptor);
    services.AddDataProtection()
      .SetApplicationName("mml.media")
      .PersistKeysToFileSystem(new DirectoryInfo(folder))
      .AddKeyManagementOptions(options => options.XmlEncryptor = keyEncryptor);
    return new LivestreamSecretProtector(services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>());
  }

  [Fact]
  public void KeyFiles_AreEncryptedWithTheSecret()
  {
    var folder = Directory.CreateTempSubdirectory("livestream-keys").FullName;
    try
    {
      var secret = new string('s', LivestreamKeyEncryptor.MinSecretLength);
      var protectedSecret = FileProtector(folder, secret).Protect(new LivestreamSecret { Password = "password" });

      var keyFile = File.ReadAllText(Assert.Single(Directory.GetFiles(folder)));
      Assert.Contains("encryptedKey", keyFile);
      Assert.DoesNotContain("<masterKey", keyFile);
      Assert.Equal("password", FileProtector(folder, secret).Unprotect(protectedSecret)!.Password);
      Assert.Null(FileProtector(folder, secret + "x").Unprotect(protectedSecret));
    }
    finally
    {
      Directory.Delete(folder, true);
    }
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("fifteen chars!!")]
  public void KeyEncryptor_WithoutValidSecret_PreventsTheStart(string? secret)
  {
    var error = Assert.Throws<InvalidOperationException>(() => new LivestreamKeyEncryptor(secret));

    Assert.Contains("LIVESTREAM_KEY_SECRET_FILE", error.Message);
  }

  [Fact]
  public void LoadSecret_WithoutConfiguredSecret_CreatesItOnceAndReusesIt()
  {
    var folder = Directory.CreateTempSubdirectory("livestream-key").FullName;
    try
    {
      var path = Path.Combine(folder, "livestream.secret");

      var created = LivestreamKeyEncryptor.LoadSecret(null, path);

      Assert.True(created.Length >= LivestreamKeyEncryptor.MinSecretLength);
      Assert.Equal(created, File.ReadAllText(path));
      Assert.Equal(created, LivestreamKeyEncryptor.LoadSecret("", path));
      Assert.Equal("configured secret value", LivestreamKeyEncryptor.LoadSecret("configured secret value", path));
    }
    finally
    {
      Directory.Delete(folder, true);
    }
  }

  [Fact]
  public void LoadSecret_WithoutFolder_PreventsTheStart()
  {
    var error = Assert.Throws<InvalidOperationException>(() => LivestreamKeyEncryptor.LoadSecret(null, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "livestream.secret")));

    Assert.Contains("LIVESTREAM_KEY_SECRET_FILE", error.Message);
  }

  [Fact]
  public void PushSecret_VerifiesOnlyTheHashedPassword()
  {
    var password = LivestreamPushSecret.Generate();
    var hash = LivestreamPushSecret.Hash(password);

    Assert.Equal(32, password.Length);
    Assert.Matches("^[A-Za-z0-9_-]+$", password);
    Assert.DoesNotContain(password, hash);
    Assert.True(LivestreamPushSecret.Verify(password, hash));
    Assert.False(LivestreamPushSecret.Verify(password + "x", hash));
    Assert.False(LivestreamPushSecret.Verify(null, hash));
    Assert.False(LivestreamPushSecret.Verify(password, null));
  }

  [Theory]
  [InlineData("sha256")]
  [InlineData("sha256$no base64")]
  [InlineData("sha256$AAAA$AAAA")]
  [InlineData("md5$AAAA")]
  [InlineData("pbkdf2-sha512$210000$AAAA$AAAA")]
  public void PushSecret_RejectsMalformedHashes(string hash)
  {
    Assert.False(LivestreamPushSecret.Verify("password", hash));
  }

  [Theory]
  [InlineData("https://user:pass@radio.example/live?token=abc&format=mp3", "https://radio.example/live?format=mp3", "user", "pass", "token=abc")]
  [InlineData("rtsp://cam.example:554/stream", "rtsp://cam.example:554/stream", null, null, null)]
  [InlineData("srt://encoder.example:9000?streamid=live&passphrase=very%20secret", "srt://encoder.example:9000/?streamid=live", null, null, "passphrase=very%20secret")]
  [InlineData("http://user@radio.example/live?ApiKey=1&key=2", "http://radio.example/live", "user", null, "ApiKey=1&key=2")]
  [InlineData("https://cdn.example/live.m3u8?X-Amz-Signature=s&X-Amz-Credential=c&jwt=j&sig=g&quality=hd", "https://cdn.example/live.m3u8?quality=hd", null, null, "X-Amz-Signature=s&X-Amz-Credential=c&jwt=j&sig=g")]
  public void SplitCredentials_MovesCredentialsOutOfTheUrl(string url, string expectedUrl, string? username, string? password, string? query)
  {
    var (source, secret) = LivestreamSourceExtensions.SplitCredentials(url)!.Value;

    Assert.Equal(expectedUrl, source.Url);
    Assert.Null(source.QueryName);
    Assert.Equal((username, password, query), (secret.Username, secret.Password, secret.Query));
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("radio.example/live")]
  public void SplitCredentials_WithoutAbsoluteUrl_ReturnsNull(string? url)
  {
    Assert.Null(LivestreamSourceExtensions.SplitCredentials(url));
  }

  [Theory]
  [InlineData("Connection to rtsp://admin:geheim@cam.example/live failed", "rtsp://***@cam.example/live")]
  [InlineData("GET https://radio.example/live?format=mp3&token=abc returned 401", "?format=mp3&token=***")]
  [InlineData("Authorization: Bearer eyJhbGciOi.payload.sig", "Bearer ***")]
  [InlineData("stderr: key hunter2 rejected", "key *** rejected")]
  public void Redact_RemovesCredentials(string text, string expected)
  {
    var redacted = LivestreamSourceExtensions.Redact(text, new LivestreamSecret { Password = "hunter2" });

    Assert.Contains(expected, redacted);
    Assert.DoesNotContain("geheim", redacted);
    Assert.DoesNotContain("abc", redacted);
    Assert.DoesNotContain("hunter2", redacted);
  }

  [Fact]
  public void Redact_IgnoresShortCredentialsAndEmptyText()
  {
    Assert.Equal("a b", LivestreamSourceExtensions.Redact("a b", new LivestreamSecret { Username = "a" }));
    Assert.Equal(string.Empty, LivestreamSourceExtensions.Redact(null));
  }
}
