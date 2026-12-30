using Media.API.Controllers.Recordings;
using Media.API.HostedServices;
using Media.API.Services.ClientAccess;
using Media.API.Services.Evaluation;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Recordings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Recordings;

public class StreamPeaksTests
{
  private readonly Guid id = Guid.NewGuid();
  private readonly Mock<IRecordRepository> repository = new();
  private readonly Mock<IAudioPeaks> audioPeaks = new();

  private readonly ListenerCounter listeners = new();
  private readonly MemoryCache cache = new(new MemoryCacheOptions());

  public StreamPeaksTests()
  {
    repository.Setup(r => r.StreamRecord(id)).Returns(() => new("audio/mpeg", new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.DeleteOnClose)));
    repository.Setup(r => r.Exists(id)).Returns(true);
    repository.Setup(r => r.IsInGroup(id, It.IsAny<IEnumerable<Guid>>())).Returns(true);
    repository.Setup(r => r.AudioFile(id)).Returns(("record.mp3", TimeSpan.FromMinutes(3)));
    repository.Setup(r => r.Peaks(id)).Returns((byte[]?)null);
  }

  private StreamController Controller(string role = "Client", string statistics = "")
  {
    var authClient = new Mock<IAuthorizationClient>().GrantAll();
    authClient.Setup(a => a.GetGroups("client")).ReturnsAsync([Guid.NewGuid()]);
    var claims = new List<Claim> { new("sub", role == "Admin" ? TestEnvironment.AdminSubject : "client"), new(Claims.Role, role) };
    var peaks = new RecordPeaksService(repository.Object, audioPeaks.Object, cache, NullLogger<RecordPeaksService>.Instance);
    var settings = new Mock<ISettingRepository>();
    settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<string>())).Returns(statistics);
    var reports = new PlayReportService(settings.Object, repository.Object, new PlayBuffer(), listeners);
    return new StreamController(repository.Object, new RecordQueryService(repository.Object, Mock.Of<Media.Application.Contracts.Services.Ai.ISemanticSearch>()), authClient.Object, peaks, reports)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  [Fact]
  public async Task Play_CountsTheClientOncePerHourWithoutAReport()
  {
    Assert.IsType<FileStreamResult>(await Controller().Play(id));
    await Controller().Play(id);

    var count = Assert.Single(listeners.Counts(DateTime.UtcNow));
    Assert.Equal((1, 1), (count.HourListeners, count.DayListeners));
  }

  [Fact]
  public async Task Play_DoesNotCountDownloadsAdminsRejectedRequestsOrDisabledStatistics()
  {
    await Controller().Get(id);
    await Controller("Admin").Play(id);
    await Controller(statistics: "false").Play(id);
    repository.Setup(r => r.IsInGroup(id, It.IsAny<IEnumerable<Guid>>())).Returns(false);
    Assert.IsType<ForbidResult>(await Controller().Play(id));

    Assert.Empty(listeners.Counts(DateTime.UtcNow));
  }

  [Fact]
  public async Task Peaks_ReturnsStoredPeaksWithoutMeasuring()
  {
    repository.Setup(r => r.Peaks(id)).Returns([0, 128, 255]);

    var peaks = (await Controller().Peaks(id, CancellationToken.None)).Value!;

    Assert.Equal([0, 128, 255], peaks);
    audioPeaks.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Peaks_MeasuresAndStoresMissingPeaks()
  {
    audioPeaks.Setup(a => a.Compute("record.mp3", TimeSpan.FromMinutes(3), RecordPeaksService.MinPeaks, It.IsAny<CancellationToken>())).ReturnsAsync([7, 9]);

    var peaks = (await Controller().Peaks(id, CancellationToken.None)).Value!;

    Assert.Equal([7, 9], peaks);
    repository.Verify(r => r.SavePeaks(id, new byte[] { 7, 9 }));
  }

  [Fact]
  public async Task Peaks_ReturnsNoPeaksIfTheyCanNotBeMeasured()
  {
    audioPeaks.Setup(a => a.Compute(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("broken"));

    var peaks = (await Controller().Peaks(id, CancellationToken.None)).Value!;

    Assert.Empty(peaks);
    repository.Verify(r => r.SavePeaks(It.IsAny<Guid>(), It.IsAny<byte[]>()), Times.Never);
  }

  [Fact]
  public async Task Peaks_DoesNotMeasureAFailedRecordAgainForAWhile()
  {
    audioPeaks.Setup(a => a.Compute(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("broken"));

    await Controller().Peaks(id, CancellationToken.None);
    var peaks = (await Controller().Peaks(id, CancellationToken.None)).Value!;

    Assert.Empty(peaks);
    audioPeaks.Verify(a => a.Compute(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Peaks_ReturnsMeasuredPeaksIfAConcurrentRequestStoredThemFirst()
  {
    audioPeaks.Setup(a => a.Compute(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([7, 9]);
    repository.Setup(r => r.SavePeaks(id, It.IsAny<byte[]>())).Throws(new InvalidOperationException("duplicate key"));

    var peaks = (await Controller().Peaks(id, CancellationToken.None)).Value!;

    Assert.Equal([7, 9], peaks);
  }

  [Fact]
  public async Task Peaks_IsForbiddenForRecordsOfOtherGroups()
  {
    repository.Setup(r => r.IsInGroup(id, It.IsAny<IEnumerable<Guid>>())).Returns(false);

    var result = await Controller().Peaks(id, CancellationToken.None);

    Assert.IsType<ForbidResult>(result.Result);
  }

  [Fact]
  public void Count_TakesOnePeakPerTwoSecondsWithinTheLimits()
  {
    Assert.Equal(RecordPeaksService.MinPeaks, RecordPeaksService.Count(TimeSpan.FromMinutes(3)));
    Assert.Equal(3600, RecordPeaksService.Count(TimeSpan.FromHours(2)));
    Assert.Equal(RecordPeaksService.MaxPeaks, RecordPeaksService.Count(TimeSpan.FromHours(10)));
  }

  [Fact]
  public async Task MeasurePeaks_MeasuresTheRecordsWithoutPeaksNewestFirst()
  {
    var other = Guid.NewGuid();
    var measured = new List<Guid>();
    repository.Setup(r => r.WithoutPeaks()).Returns([other, id]);
    repository.Setup(r => r.Peaks(other)).Returns((byte[]?)null);
    repository.Setup(r => r.AudioFile(other)).Returns(("other.mp3", TimeSpan.FromMinutes(1)));
    audioPeaks.Setup(a => a.Compute(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([1]);
    repository.Setup(r => r.SavePeaks(It.IsAny<Guid>(), It.IsAny<byte[]>())).Callback<Guid, byte[]>((record, _) => measured.Add(record));
    var service = new MeasurePeaks(repository.Object, new RecordPeaksService(repository.Object, audioPeaks.Object, cache, NullLogger<RecordPeaksService>.Instance), NullLogger<MeasurePeaks>.Instance);

    Assert.Equal(2, await service.Run(CancellationToken.None));
    Assert.Equal([other, id], measured);
  }

  [Fact]
  public void Scale_ScalesToTheLoudestPart()
  {
    Assert.Equal([0, 128, 255], AudioPeaks.Scale([0, 500, 1000]));
    Assert.Equal([0, 0], AudioPeaks.Scale([0, 0]));
  }

  /// <summary>
  /// Runs ffmpeg, if it is installed, on a generated tone that is silent in its first half.
  /// </summary>
  [Fact]
  public async Task Compute_MeasuresTheLoudnessOfTheParts()
  {
    var file = Path.Combine(TestEnvironment.CreateTempFolder(), "tone.mp3");
    try
    {
      using (var process = Process.Start(new ProcessStartInfo("ffmpeg", ["-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-af", "volume=enable='lt(t,1)':volume=0", "-y", file]) { RedirectStandardError = true }))
      {
        await process!.WaitForExitAsync();
      }
    }
    catch (System.ComponentModel.Win32Exception)
    {
      Assert.Skip("ffmpeg is not installed.");
    }

    var peaks = await new AudioPeaks().Compute(file, TimeSpan.FromSeconds(2), 4, CancellationToken.None);

    Assert.Equal(4, peaks.Length);
    Assert.True(peaks[0] < 20, $"first part {peaks[0]}");
    Assert.True(peaks[3] > 200, $"last part {peaks[3]}");
  }
}
