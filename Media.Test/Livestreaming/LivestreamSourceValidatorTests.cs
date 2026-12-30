using Media.Application.Constants.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Application.Types.Livestreaming;
using Media.Infrastructure.Services.Livestreaming;
using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

public class LivestreamSourceValidatorTests
{
  private readonly LivestreamOptions options = new();

  private LivestreamSourceValidator Create() => new(options, () => [(IPAddress.Parse("172.18.0.5"), 16)]);

  private Task<string?> Validate(LivestreamSourceType type, LivestreamSource source) => Create().Validate(type, source);

  [Theory]
  [InlineData(LivestreamSourceType.HttpPull, "https://radio.example/live")]
  [InlineData(LivestreamSourceType.HttpPull, "http://192.168.1.20:8000/live")]
  [InlineData(LivestreamSourceType.RtspSrtPull, "rtsp://10.0.0.8:554/stream")]
  [InlineData(LivestreamSourceType.RtspSrtPull, "srt://[2001:db8::1]:9000")]
  [InlineData(LivestreamSourceType.WebRtcPull, "https://whep.example/live/whep")]
  public async Task Validate_AcceptsPublicAndPrivateNetworks(LivestreamSourceType type, string url)
  {
    Assert.Null(await Validate(type, new LivestreamSource { Url = url }));
  }

  [Theory]
  [InlineData(LivestreamSourceType.HttpPull, null)]
  [InlineData(LivestreamSourceType.HttpPull, "radio.example/live")]
  [InlineData(LivestreamSourceType.HttpPull, "rtsp://cam.example/live")]
  [InlineData(LivestreamSourceType.HttpPull, "file:///etc/passwd")]
  [InlineData(LivestreamSourceType.HttpPull, "https://user:pass@radio.example/live")]
  [InlineData(LivestreamSourceType.HttpPull, "https://radio.example/live#part")]
  [InlineData(LivestreamSourceType.RtspSrtPull, "http://cam.example/live")]
  public async Task Validate_RejectsInvalidUrls(LivestreamSourceType type, string? url)
  {
    Assert.Equal(LivestreamErrors.InvalidUrl, await Validate(type, new LivestreamSource { Url = url }));
  }

  [Theory]
  [InlineData("http://localhost:8080")]
  [InlineData("http://LOCALHOST.:8080")]
  [InlineData("http://api.localhost")]
  [InlineData("http://wekode.mml.db:5432")]
  [InlineData("http://127.0.0.1")]
  [InlineData("http://[::1]/")]
  [InlineData("http://0.0.0.0/")]
  [InlineData("http://169.254.169.254/latest/meta-data")]
  [InlineData("http://[fe80::1]/")]
  [InlineData("http://224.0.0.1/")]
  [InlineData("http://172.18.0.2:5432")]
  [InlineData("http://[::ffff:127.0.0.1]/")]
  public async Task Validate_RejectsTheServerAndInternalServices(string url)
  {
    Assert.Equal(LivestreamErrors.ForbiddenHost, await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = url }));
  }

  [Fact]
  public async Task Validate_OwnNetworksCanBeAllowed()
  {
    options.DenyOwnNetworks = false;

    Assert.Null(await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "http://172.18.0.2:8000" }));
  }

  [Fact]
  public async Task Validate_AllowedHostsRestrictTheHosts()
  {
    options.AllowedHosts = ["*.radio.example"];

    Assert.Null(await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "https://live.radio.example/a" }));
    Assert.Equal(LivestreamErrors.ForbiddenHost, await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "https://10.0.0.1/a" }));
  }

  [Fact]
  public async Task Validate_UnresolvableHostIsAllowed()
  {
    Assert.Null(await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "http://encoder.invalid/live" }));
  }

  [Theory]
  [InlineData(null, LivestreamErrors.InvalidChannel)]
  [InlineData("../admin", LivestreamErrors.InvalidChannel)]
  [InlineData("de-1", null)]
  public async Task Validate_ChannelServerNeedsAChannel(string? channel, string? error)
  {
    Assert.Equal(error, await Validate(LivestreamSourceType.ChannelServer, new LivestreamSource { Url = "https://channels.example", Channel = channel }));
  }

  [Theory]
  [InlineData("X-Api-Key", null, null)]
  [InlineData(null, "access_token", null)]
  [InlineData("X-Api-Key", "token", LivestreamErrors.InvalidTokenName)]
  [InlineData("X-Api-Key\r\nHost: evil", null, LivestreamErrors.InvalidTokenName)]
  public async Task Validate_ChecksTheTokenName(string? header, string? query, string? error)
  {
    Assert.Equal(error, await Validate(LivestreamSourceType.HttpPull, new LivestreamSource { Url = "https://radio.example", HeaderName = header, QueryName = query }));
  }

  [Theory]
  [InlineData("hw:1,0", new[] { 1, 2 }, null)]
  [InlineData("alsa_input.usb-Behringer.analog-stereo", new[] { 3 }, null)]
  [InlineData(null, new[] { 1 }, LivestreamErrors.InvalidDevice)]
  [InlineData("hw:1,0; rm -rf /", new[] { 1 }, LivestreamErrors.InvalidDevice)]
  [InlineData("hw:1,0", new int[0], LivestreamErrors.InvalidInputs)]
  [InlineData("hw:1,0", new[] { 1, 2, 3 }, LivestreamErrors.InvalidInputs)]
  [InlineData("hw:1,0", new[] { 1, 1 }, LivestreamErrors.InvalidInputs)]
  [InlineData("hw:1,0", new[] { 0 }, LivestreamErrors.InvalidInputs)]
  [InlineData("hw:1,0", new[] { 65 }, LivestreamErrors.InvalidInputs)]
  public async Task Validate_LocalInputNeedsDeviceAndInputs(string? device, int[] inputs, string? error)
  {
    Assert.Equal(error, await Validate(LivestreamSourceType.LocalInput, new LivestreamSource { Device = device, Inputs = [.. inputs] }));
  }

  [Fact]
  public async Task Validate_PushSourceNeedsNoSettings()
  {
    Assert.Null(await Validate(LivestreamSourceType.IcecastPush, new LivestreamSource()));
  }
}
