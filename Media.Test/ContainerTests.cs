using Autofac;
using Autofac.Extensions.DependencyInjection;
using Media.API;
using Media.API.Extensions;
using Media.API.Services;
using Media.API.Services.Ai;
using Media.API.Services.Evaluation;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Federation;
using Media.Application.Models.Federation;
using Media.Application.Models.Livestreaming;
using Media.Application.Models.Sharing;
using Media.DBContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Media.Test;

public class ContainerTests
{
  [Fact]
  public void EveryController_CanBeCreated()
  {
    var folder = TestEnvironment.CreateTempFolder();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["OpenId:Issuer"] = "https://identity.example/",
      ["ApiClient:ClientId"] = "media",
      ["ApiClient:ClientSecret"] = "secret",
    }).Build();
    var services = new ServiceCollection();
    services.AddSingleton<IConfiguration>(configuration);
    services.AddLogging();
    services.AddMemoryCache();
    services.AddSignalR();
    services.AddAuth(configuration);
    services.AddOptions<ShareOptions>();
    services.AddSingleton<ListenerCounter>();
    services.AddSingleton<PlayBuffer>();
    services.AddScoped<PlayReportService>();
    services.AddSingleton<AiActivity>();
    services.AddSingleton<IAiJobNotifier>(provider => provider.GetRequiredService<AiActivity>());
    services.AddSingleton(Mock.Of<IAiClient>());
    services.AddSingleton(Mock.Of<IFederationClient>());
    services.AddSingleton(Mock.Of<Media.API.Services.Sharing.IShareLinkRevocationQueue>());
    services.AddLivestreams(new LivestreamOptions { KeysPath = Path.Combine(folder, "keys"), GeneratedKeySecretPath = Path.Combine(folder, "secret") }, new MediaMtxOptions());

    var builder = new ContainerBuilder();
    builder.Populate(services);
    builder.RegisterInstance<Func<ApplicationDBContext>>(() => new ApplicationDBContext(new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql("Host=unused").Options));
    builder.RegisterShared();
    builder.RegisterLibrary();
    builder.RegisterRecordings();
    builder.RegisterClientAccess();
    builder.RegisterSharing(configuration);
    builder.RegisterAi();
    builder.RegisterBackup(configuration);
    builder.RegisterFederation(new FederationOptions { KeysPath = Path.Combine(folder, "federation"), UploadPath = Path.Combine(folder, "uploads") });
    using var container = builder.Build();
    using var scope = container.BeginLifetimeScope();

    var types = typeof(Startup).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) || typeof(Hub).IsAssignableFrom(t)).ToList();
    Assert.NotEmpty(types);
    foreach (var type in types.SelectMany(t => t.GetConstructors().Single().GetParameters()).Select(p => p.ParameterType).Append(typeof(StorageService)).Distinct())
    {
      Assert.NotNull(scope.Resolve(type));
    }
  }
}
