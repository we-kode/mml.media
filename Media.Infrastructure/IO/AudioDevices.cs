using Media.Application.Contracts.IO;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Lists the ALSA capture devices from /proc/asound and the sources of the PulseAudio or PipeWire server with ffmpeg. The lists are cached for 5 seconds.
/// </summary>
public partial class AudioDevices(IMemoryCache cache, string root = "/proc/asound", string ffmpeg = "ffmpeg") : IAudioDevices
{
  private const string CacheKey = "livestream.audioDevices";
  private const string VirtualCacheKey = "livestream.virtualAudioDevices";
  private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(5);
  private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(5);

  public IList<AudioDevice> List() =>
    cache.GetOrCreate(CacheKey, entry =>
    {
      entry.AbsoluteExpirationRelativeToNow = CacheDuration;
      return Load();
    }) ?? [];

  public async Task<IList<AudioDevice>> ListVirtual(CancellationToken cancellationToken = default)
  {
    // the list is loaded without the token of the caller, so a cancelled request does not cache an empty list
    var load = cache.GetOrCreateAsync(VirtualCacheKey, async entry =>
    {
      entry.AbsoluteExpirationRelativeToNow = CacheDuration;
      return await LoadVirtual().ConfigureAwait(false);
    });
    return await load.WaitAsync(cancellationToken).ConfigureAwait(false) ?? [];
  }

  /// <summary>
  /// Reads the sources from the output of <c>ffmpeg -sources pulse</c>, e.g. <c>* mml.monitor [Monitor of Null Output] (none)</c>.
  /// </summary>
  /// <param name="output">The standard output of ffmpeg.</param>
  /// <returns>The sources with unknown number of inputs.</returns>
  public static IList<AudioDevice> ParseSources(string output) =>
    [.. output.Split('\n')
      .Select(line => SourcePattern().Match(line.TrimEnd('\r')))
      .Where(match => match.Success)
      .Select(match => new AudioDevice(match.Groups["device"].Value, match.Groups["name"].Value.Trim(), null))];

  private async Task<IList<AudioDevice>> LoadVirtual()
  {
    var output = string.Empty;
    using var timeout = new CancellationTokenSource(ListTimeout);
    try
    {
      await FfmpegProcess.Run(["-hide_banner", "-nostdin", "-sources", "pulse"], null, async (stream, token) =>
      {
        using var reader = new StreamReader(stream);
        output = await reader.ReadToEndAsync(token).ConfigureAwait(false);
      }, line => line, ListTimeout, timeout.Token, ffmpeg).ConfigureAwait(false);
    }
    catch (Exception e) when (e is Win32Exception or InvalidOperationException or OperationCanceledException)
    {
      return [];
    }

    return ParseSources(output);
  }

  private List<AudioDevice> Load()
  {
    var pcm = Path.Combine(root, "pcm");
    if (!File.Exists(pcm))
    {
      return [];
    }

    var cards = ReadCards();
    var devices = new List<AudioDevice>();
    foreach (var line in File.ReadLines(pcm))
    {
      var match = PcmPattern().Match(line);
      if (!match.Success || !line.Contains("capture", StringComparison.Ordinal))
      {
        continue;
      }

      var card = int.Parse(match.Groups["card"].Value);
      var device = int.Parse(match.Groups["device"].Value);
      var cardName = cards.GetValueOrDefault(card, $"Card {card}");
      devices.Add(new AudioDevice($"hw:{card},{device}", $"{cardName} – {match.Groups["name"].Value.Trim()}", ReadChannels(card, device)));
    }

    return devices;
  }

  private Dictionary<int, string> ReadCards()
  {
    var path = Path.Combine(root, "cards");
    return !File.Exists(path)
      ? []
      : File.ReadLines(path)
        .Select(line => CardPattern().Match(line))
        .Where(match => match.Success)
        .ToDictionary(match => int.Parse(match.Groups["card"].Value), match => match.Groups["name"].Value.Trim());
  }

  private int? ReadChannels(int card, int device)
  {
    var path = Path.Combine(root, $"card{card}", $"stream{device}");
    if (!File.Exists(path))
    {
      return null;
    }

    var capture = File.ReadAllText(path).Split("Capture:", 2);
    var match = capture.Length < 2 ? Match.Empty : ChannelsPattern().Match(capture[1]);
    return match.Success ? int.Parse(match.Groups["channels"].Value) : null;
  }

  [GeneratedRegex(@"^(?<card>\d+)-(?<device>\d+):\s*[^:]*:\s*(?<name>[^:]*):")]
  private static partial Regex PcmPattern();

  [GeneratedRegex(@"^\s*(?<card>\d+)\s+\[[^\]]*\]:\s*.*?\s-\s+(?<name>.+)$")]
  private static partial Regex CardPattern();

  [GeneratedRegex(@"Channels:\s*(?<channels>\d+)")]
  private static partial Regex ChannelsPattern();

  [GeneratedRegex(@"^[* ] (?<device>[A-Za-z0-9_.:,=\-]{1,100}) \[(?<name>[^\]]*)\] \([^)]*\)$")]
  private static partial Regex SourcePattern();
}
