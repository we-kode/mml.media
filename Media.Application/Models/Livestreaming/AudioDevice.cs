namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Sound card input of the server, which can be used as source of a livestream.
/// </summary>
/// <param name="Device">Name of the device for the source, e.g. hw:1,0.</param>
/// <param name="Name">Name of the sound card and the device.</param>
/// <param name="Channels">Number of inputs of the device or null, if unknown.</param>
public record AudioDevice(string Device, string Name, int? Channels);
