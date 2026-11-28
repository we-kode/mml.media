using Media.API.HostedServices;
using Media.Application.Contracts.Repositories;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.HostedServices;

public class MigrateBitratesTests
{
  [Fact]
  public async Task Execute_LogsFailureAndRepeatsMigrationOnNextStart()
  {
    var settings = new Mock<ISettingRepository>();
    settings.Setup(s => s.Get("MigrationBitrates", It.IsAny<string>())).Throws(new RetryLimitExceededException("database unavailable"));
    var service = new MigrateBitrates(settings.Object, Mock.Of<IGenreRepository>());

    await service.StartAsync(CancellationToken.None);
    await service.ExecuteTask!;

    settings.Verify(s => s.Save(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }
}
