using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Infrastructure.Exceptions;
using Media.Infrastructure.Services.Ai;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class SemanticSearchTests
{
  private readonly Mock<IAiClient> client = new();
  private readonly Mock<IVectorStore> vectors = new();
  private readonly Mock<IAiSettingsService> settings = new();
  private readonly Mock<IRecordRepository> records = new();

  public SemanticSearchTests()
  {
    vectors.Setup(v => v.IsAvailable).Returns(true);
    vectors.Setup(v => v.Search(It.IsAny<float[]>(), "embed", It.IsAny<double>(), It.IsAny<int>())).ReturnsAsync([Guid.Empty]);
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true, Embedding = new AiEndpoint("http://llm", "embed", null) });
    client.Setup(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync([[1f]]);
  }

  private SemanticSearch Create() => new(settings.Object, client.Object, vectors.Object, records.Object, new MemoryCache(new MemoryCacheOptions()), NullLogger<SemanticSearch>.Instance);

  [Theory]
  [InlineData(null)]
  [InlineData("grace")]
  public async Task Matches_LeavesSingleWordsToTheFullTextSearch(string? text)
  {
    Assert.Empty(await Create().Matches(text));
    client.Verify(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  [Fact]
  public async Task Similar_ReturnsVersionsOfTheTitleAndSimilarTranscriptsVisibleToTheClient()
  {
    var id = Guid.NewGuid();
    var live = Guid.NewGuid();
    var similar = Guid.NewGuid();
    var hidden = Guid.NewGuid();
    var groups = new List<Guid> { Guid.NewGuid() };
    records.Setup(r => r.Titles(true, groups))
      .Returns([(id, "01 Amazing Grace"), (live, "Amazing Grace (live)"), (similar, "Other song"), (Guid.NewGuid(), "Unrelated")]);
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true, SemanticThreshold = 0.3, Embedding = new AiEndpoint("http://llm", "embed", null) });
    vectors.Setup(v => v.Similar(id, "embed", 0.85, 20)).ReturnsAsync([hidden, similar, live]);

    var ids = await Create().Similar(id, true, groups, 20);

    Assert.Equal([live, similar], ids);
  }

  [Fact]
  public async Task Similar_FindsVersionsOfTheTitleWithoutSemanticSearch()
  {
    var id = Guid.NewGuid();
    var live = Guid.NewGuid();
    records.Setup(r => r.Titles(false, It.IsAny<IList<Guid>>())).Returns([(id, "Amazing Grace"), (live, "amazing grace!")]);
    settings.Setup(s => s.Current()).Returns(new AiConfiguration());

    Assert.Equal([live], await Create().Similar(id, false, [], 20));
    vectors.Verify(v => v.Similar(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<double>(), It.IsAny<int>()), Times.Never);
  }

  [Fact]
  public async Task Matches_EmbedsARepeatedSearchOnlyOnce()
  {
    var search = Create();

    Assert.Single(await search.Matches("what about grace"));
    Assert.Single(await search.Matches("what about grace"));

    client.Verify(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Matches_PausesAfterAFailureOfTheEmbeddingApi()
  {
    client.Setup(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new AiRequestException("down"));
    var search = Create();

    Assert.Empty(await search.Matches("what about grace"));
    Assert.Empty(await search.Matches("what about peace"));

    client.Verify(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Matches_FindsNothingWithoutEmbeddingModel()
  {
    settings.Setup(s => s.Current()).Returns(new AiConfiguration { Enabled = true });

    Assert.Empty(await Create().Matches("what about grace"));
    vectors.Verify(v => v.Search(It.IsAny<float[]>(), It.IsAny<string>(), It.IsAny<double>(), It.IsAny<int>()), Times.Never);
  }
}
