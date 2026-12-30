using Autofac;
using Media.API.Services.Ai;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Media.Infrastructure.Services.Ai;
using Microsoft.AspNetCore.DataProtection;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiJobSchedulerTests
{
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<IVectorStore> vectors = new();
  private readonly Mock<ISettingRepository> settings = new();

  private AiJobScheduler Create(bool vectorStore, string embeddingModel)
  {
    vectors.Setup(v => v.IsAvailable).Returns(vectorStore);
    settings.Setup(s => s.Get(AiSettings.EmbeddingEndpointKey, It.IsAny<string>())).Returns("http://llm");
    settings.Setup(s => s.Get(AiSettings.EmbeddingModelKey, It.IsAny<string>())).Returns(embeddingModel);
    return new AiJobScheduler(settings.Object, ai.Object, Mock.Of<ITranscriptRepository>(), vectors.Object);
  }

  [Fact]
  public void Container_ResolvesSchedulerAndSettingsServiceWithoutCycle()
  {
    var builder = new ContainerBuilder();
    builder.RegisterType<AiSettingsService>().AsSelf().AsImplementedInterfaces();
    builder.RegisterType<AiJobScheduler>().AsImplementedInterfaces();
    builder.RegisterInstance(settings.Object);
    builder.RegisterInstance(ai.Object);
    builder.RegisterInstance(vectors.Object);
    builder.RegisterInstance(Mock.Of<ITranscriptRepository>());
    builder.RegisterInstance(Mock.Of<IAiClient>());
    builder.RegisterInstance(Mock.Of<IAiJobNotifier>());
    builder.RegisterInstance<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
    using var container = builder.Build();

    Assert.NotNull(container.Resolve<IAiJobScheduler>());
    Assert.NotNull(container.Resolve<AiSettingsService>());
  }

  [Theory]
  [InlineData(false, "embed")]
  [InlineData(true, "")]
  public async Task ScheduleMissingEmbeddings_CreatesNoVectorsWithoutPgvectorOrEmbeddingModel(bool vectorStore, string model)
  {
    Assert.Equal(0, await Create(vectorStore, model).ScheduleMissingEmbeddings());

    vectors.Verify(v => v.Missing(It.IsAny<string>()), Times.Never);
    ai.Verify(a => a.Enqueue(It.IsAny<IEnumerable<Guid>>(), It.IsAny<AiJobStep>(), It.IsAny<bool>()), Times.Never);
  }

  [Theory]
  [InlineData("http://shared", 1)]
  [InlineData("", 0)]
  public async Task ScheduleMissingEmbeddings_UsesTheSharedApiWithoutAnOwnOne(string endpoint, int expected)
  {
    vectors.Setup(v => v.Missing("embed")).ReturnsAsync([Guid.NewGuid()]);
    var scheduler = Create(true, "embed");
    settings.Setup(s => s.Get(AiSettings.EmbeddingEndpointKey, It.IsAny<string>())).Returns(string.Empty);
    settings.Setup(s => s.Get(AiSettings.SharedEndpointKey, It.IsAny<string>())).Returns(endpoint);

    Assert.Equal(expected, await scheduler.ScheduleMissingEmbeddings());
  }

  [Fact]
  public async Task ScheduleMissingEmbeddings_EmbedsRecordsWithoutVectorsOfTheConfiguredModel()
  {
    var missing = Guid.NewGuid();
    vectors.Setup(v => v.Missing("embed-2")).ReturnsAsync([missing]);

    Assert.Equal(1, await Create(true, "embed-2").ScheduleMissingEmbeddings());

    ai.Verify(a => a.Enqueue(It.Is<IEnumerable<Guid>>(ids => ids.Single() == missing), AiJobStep.Embed, false));
  }
}
