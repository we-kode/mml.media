using Media.API.Extensions;
using Media.Application.Constants;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Validation.SystemNetHttp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test;

public class StartupTests
{
  [Fact]
  public void RateLimits_EveryPolicyHasLimits()
  {
    var names = typeof(RateLimits).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

    Assert.Equal(names.Order(), RateLimits.Policies.Keys.Order());
    Assert.All(RateLimits.Policies.Values, limit => Assert.True(limit.Permits > 0 && limit.Window > TimeSpan.Zero));
  }

  [Fact]
  public void ConfigureAuth_SendsApiClientCredentialsWithOpenIddictValidationRequests()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["OpenId:Issuer"] = "https://identity.example/",
      ["ApiClient:ClientId"] = "media",
      ["ApiClient:ClientSecret"] = "secret",
    }).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddAuth(configuration);
    using var provider = services.BuildServiceProvider();

    using var client = new HttpClient();
    foreach (var action in provider.GetRequiredService<IOptionsMonitor<OpenIddictValidationSystemNetHttpOptions>>().CurrentValue.HttpClientActions)
    {
      action(client);
    }

    Assert.Equal("media", client.DefaultRequestHeaders.GetValues("ClientId").Single());
    Assert.Equal("secret", client.DefaultRequestHeaders.GetValues("ClientSecret").Single());
  }

  [Fact]
  public async Task RetryTransient_RetriesTransientFailures()
  {
    var attempts = 0;

    await InfrastructureStartup.Retry("Database", () => ++attempts < 2 ? throw new RetryLimitExceededException("unavailable") : Task.CompletedTask, TimeSpan.FromSeconds(30));

    Assert.Equal(2, attempts);
  }

  [Fact]
  public async Task RetryTransient_FailsFastOnOtherFailures()
  {
    var attempts = 0;

    await Assert.ThrowsAsync<InvalidOperationException>(() => InfrastructureStartup.Retry("Database", () =>
    {
      attempts++;
      throw new InvalidOperationException("instance mismatch");
    }, TimeSpan.FromSeconds(30)));

    Assert.Equal(1, attempts);
  }

  [Fact]
  public async Task RetryTransient_RethrowsAfterTimeout()
  {
    await Assert.ThrowsAsync<RetryLimitExceededException>(() => InfrastructureStartup.Retry("Database", () => throw new RetryLimitExceededException("unavailable"), TimeSpan.Zero));
  }
}
