using Media.API.HostedServices;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Library;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Recordings;

public class MigrateBitratesTests
{
  [Fact]
  public async Task Execute_LogsFailureAndRepeatsMigrationOnNextStart()
  {
    var settings = new Mock<ISettingRepository>();
    settings.Setup(s => s.Get("MigrationBitrates", It.IsAny<string>())).Throws(new RetryLimitExceededException("database unavailable"));
    var service = new MigrateBitrates(settings.Object, Mock.Of<IGenreRepository>(), NullLogger<MigrateBitrates>.Instance);

    await service.StartAsync(CancellationToken.None);
    await service.ExecuteTask!;

    settings.Verify(s => s.Save("MigrationBitrates", It.IsAny<string>()), Times.Never);
  }

  [Theory]
  [InlineData("", true)]
  [InlineData("128", false)]
  public async Task Execute_SetsTheMissingDefaultBitrate(string stored, bool saves)
  {
    var settings = new Mock<ISettingRepository>();
    settings.Setup(s => s.Get("CompressionRate", It.IsAny<string>())).Returns(stored);
    settings.Setup(s => s.Get("MigrationBitrates", It.IsAny<string>())).Returns(bool.TrueString);
    var service = new MigrateBitrates(settings.Object, Mock.Of<IGenreRepository>(), NullLogger<MigrateBitrates>.Instance);

    await service.StartAsync(CancellationToken.None);
    await service.ExecuteTask!;

    settings.Verify(s => s.Save("CompressionRate", "192"), saves ? Times.Once() : Times.Never());
  }
}
