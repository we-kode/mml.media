using Media.Application.Constants.Livestreaming;
using Media.Application.Models.Livestreaming;
using Media.Infrastructure.IO;
using Media.Infrastructure.Services.Livestreaming;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Livestreaming;

public sealed class LivestreamSourceClientsTests : IDisposable
{
  private readonly string root = Directory.CreateTempSubdirectory("asound").FullName;

  public void Dispose() => Directory.Delete(root, true);

  private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
  {
    public HttpRequestMessage? Request { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Request = request;
      return Task.FromResult(respond(request));
    }
  }

  private static HttpResponseMessage Response(HttpStatusCode status, string body = "") =>
    new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

  [Fact]
  public void AudioDevices_ListsCaptureDevicesWithInputs()
  {
    File.WriteAllText(Path.Combine(root, "cards"), " 0 [PCH            ]: HDA-Intel - HDA Intel PCH\n                      HDA Intel PCH at 0xf7f10000\n 1 [Device         ]: USB-Audio - USB Audio Device\n");
    File.WriteAllText(Path.Combine(root, "pcm"), "00-00: ALC892 Analog : ALC892 Analog : playback 1 : capture 1\n00-01: ALC892 Digital : ALC892 Digital : playback 1\n01-00: USB Audio : USB Audio : playback 1 : capture 1\n");
    Directory.CreateDirectory(Path.Combine(root, "card1"));
    File.WriteAllText(Path.Combine(root, "card1", "stream0"), "Playback:\n  Interface 1\n    Channels: 8\nCapture:\n  Interface 2\n    Channels: 2\n");

    var devices = new AudioDevices(new MemoryCache(new MemoryCacheOptions()), root).List();

    Assert.Equal(["hw:0,0", "hw:1,0"], devices.Select(d => d.Device));
    Assert.Equal("USB Audio Device – USB Audio", devices[1].Name);
    Assert.Equal([null, 2], devices.Select(d => d.Channels));
  }

  [Fact]
  public void AudioDevices_WithoutSoundCard_ReturnsEmptyList()
  {
    Assert.Empty(new AudioDevices(new MemoryCache(new MemoryCacheOptions()), Path.Combine(root, "missing")).List());
  }

  [Fact]
  public void AudioDevices_ParseSources_ReadsTheSourcesOfFfmpeg()
  {
    var output = "Auto-detected sources for pulse:\r\n* mml.monitor [Monitor of Null Output] (none)\r\n  alsa_input.usb-Mixer_01.analog-stereo [USB Mixer Analog Stereo] (audio)\n";

    var devices = AudioDevices.ParseSources(output);

    Assert.Equal(["mml.monitor", "alsa_input.usb-Mixer_01.analog-stereo"], devices.Select(d => d.Device));
    Assert.Equal(["Monitor of Null Output", "USB Mixer Analog Stereo"], devices.Select(d => d.Name));
    Assert.All(devices, d => Assert.Null(d.Channels));
  }

  [Theory]
  [InlineData("Auto-detected sources for pulse:\nCannot list sources: Generic error in an external library\n")]
  [InlineData("* bad name$ [Injected] (none)\n")]
  [InlineData("")]
  public void AudioDevices_ParseSources_IgnoresErrorsAndInvalidNames(string output)
  {
    Assert.Empty(AudioDevices.ParseSources(output));
  }

  [Fact]
  public async Task AudioDevices_ListVirtual_WithoutFfmpeg_ReturnsEmptyList()
  {
    var devices = new AudioDevices(new MemoryCache(new MemoryCacheOptions()), root, Path.Combine(root, "missing-ffmpeg"));

    Assert.Empty(await devices.ListVirtual(TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Channels_LoadsAChunkOfFilteredChannelsWithBearerApiKey()
  {
    var handler = new StubHandler(_ => Response(HttpStatusCode.OK, """{"totalCount":250,"items":[{"id":"de","name":"Deutsch","language":"de","live":true}]}"""));

    var (channels, error) = await new ChannelServerClient(new HttpClient(handler)).List("https://channels.example/base/", "key", "Deutsch & more", 100, 50, TestContext.Current.CancellationToken);

    Assert.Null(error);
    Assert.Equal(250, channels!.TotalCount);
    Assert.Equal("Deutsch", Assert.Single(channels.Items).Name);
    Assert.Equal("https://channels.example/base/api/v1/channels?filter=Deutsch%20%26%20more&skip=100&take=50", handler.Request!.RequestUri!.AbsoluteUri);
    Assert.Equal("Bearer key", handler.Request.Headers.Authorization!.ToString());
  }

  [Theory]
  [InlineData(HttpStatusCode.Unauthorized, "{}", LivestreamErrors.SourceUnauthorized)]
  [InlineData(HttpStatusCode.Forbidden, "{}", LivestreamErrors.SourceUnauthorized)]
  [InlineData(HttpStatusCode.Found, "", LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.OK, "<html>", LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.OK, "[]", LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.OK, """{"totalCount":1,"items":[{"name":"no id"}]}""", LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.OK, """{"totalCount":-1,"items":[]}""", LivestreamErrors.InvalidResponse)]
  [InlineData(HttpStatusCode.OK, """{"totalCount":3,"items":[{"id":"a","name":"a"},{"id":"b","name":"b"},{"id":"c","name":"c"}]}""", LivestreamErrors.InvalidResponse)]
  public async Task Channels_ReturnsErrorCodes(HttpStatusCode status, string body, string expected)
  {
    var (channels, error) = await new ChannelServerClient(new HttpClient(new StubHandler(_ => Response(status, body)))).List("https://channels.example", null, null, 0, 2, TestContext.Current.CancellationToken);

    Assert.Null(channels);
    Assert.Equal(expected, error);
  }

  [Fact]
  public async Task Channels_NeverConnectsToForbiddenAddresses()
  {
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    using var client = new HttpClient(ChannelServerClient.CreateHandler(new LivestreamSourceValidator(new LivestreamOptions())));

    var (_, error) = await new ChannelServerClient(client).List($"http://127.0.0.1:{port}", null, null, 0, 10, TestContext.Current.CancellationToken);

    Assert.Equal(LivestreamErrors.SourceUnreachable, error);
    Assert.False(listener.Pending());
  }
}
