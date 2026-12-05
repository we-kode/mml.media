using Media.Application.Contracts.IO;
using Media.Application.Models;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Media.Infrastructure.IO;

/// <summary>
/// Lists the ALSA capture devices from /proc/asound. The list is cached for 5 seconds.
/// </summary>
public partial class AudioDevices(IMemoryCache cache, string root = "/proc/asound") : IAudioDevices
{
  private const string CacheKey = "livestream.audioDevices";
  private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(5);

  public IList<AudioDevice> List() =>
    cache.GetOrCreate(CacheKey, entry =>
    {
      entry.AbsoluteExpirationRelativeToNow = CacheDuration;
      return Load();
    }) ?? [];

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
}
