using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models;
using Media.DBContext;
using Media.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using Npgsql;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Media.Test.Database;

public class TransactionRetryTests
{
  private static ApplicationDBContext CreateContext()
  {
    var options = new DbContextOptionsBuilder<ApplicationDBContext>()
      .UseNpgsql("Host=127.0.0.1;Port=1;Timeout=1", o => o.ExecutionStrategy(d => new TransactionAwareRetryingExecutionStrategy(d, 1, TimeSpan.FromMilliseconds(10), null)))
      .Options;
    return new ApplicationDBContext(options);
  }

  [Fact]
  public void Strategy_RetriesOnlyOutsideOfTransactionScopes()
  {
    using var context = CreateContext();
    var strategy = context.Database.CreateExecutionStrategy();
    Assert.True(strategy.RetriesOnFailure);

    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    Assert.False(strategy.RetriesOnFailure);
  }

  [Fact]
  public void Strategy_RunsQueriesInsideOfTransactionScopesOnce()
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    using var context = CreateContext();

    Assert.ThrowsAny<NpgsqlException>(() => context.Records.Any());
  }

  [Fact]
  public void Strategy_RetriesQueriesOutsideOfTransactionScopes()
  {
    using var context = CreateContext();

    Assert.Throws<RetryLimitExceededException>(() => context.Records.Any());
  }

  [Fact]
  public async Task SaveMetaData_RethrowsFailuresOtherThanUpdateConflicts()
  {
    var artists = new Mock<IArtistRepository>();
    artists.Setup(a => a.TryGetOrCreate(It.IsAny<string?>())).ThrowsAsync(new InvalidOperationException("failed"));
    var service = new RecordService(
      Mock.Of<IRecordRepository>(),
      artists.Object,
      Mock.Of<IAlbumRepository>(),
      Mock.Of<IGenreRepository>(),
      Mock.Of<ILanguageRepository>(),
      Mock.Of<ICoverLoader>(),
      Mock.Of<IFederationJobRepository>(),
      Mock.Of<IShareRuleRepository>(),
      Mock.Of<IFederationAuditLogger>(),
      Mock.Of<IAiJobScheduler>());

    await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveMetaData(new RecordMetaData(), []));
  }
}
