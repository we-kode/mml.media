using Media.Application.Contracts.Services.Livestreaming;
using Media.Application.Models.Livestreaming;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.Security.Cryptography;
using System.Text.Json;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Encrypts the credentials of livestream sources with ASP.NET Core data protection.
/// </summary>
public class LivestreamSecretProtector(IDataProtectionProvider provider) : ILivestreamSecretProtector
{
  /// <summary>
  /// Purpose of the data protector. A changed purpose makes stored credentials unreadable.
  /// </summary>
  public const string Purpose = "Livestream.Source.v1";

  private readonly IDataProtector protector = provider.CreateProtector(Purpose);

  public string Protect(LivestreamSecret secret) => protector.Protect(JsonSerializer.Serialize(secret));

  public LivestreamSecret? Unprotect(string protectedSecret)
  {
    try
    {
      return JsonSerializer.Deserialize<LivestreamSecret>(protector.Unprotect(protectedSecret));
    }
    catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
    {
      return null;
    }
  }
}
