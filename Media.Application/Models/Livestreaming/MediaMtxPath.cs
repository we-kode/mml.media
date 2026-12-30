using System.Collections.Generic;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// State of a path of MediaMTX.
/// </summary>
/// <param name="Name">Name of the path, e.g. live/{id}.</param>
/// <param name="Ready">Whether the source of the path sends.</param>
/// <param name="Readers">Sessions reading the path.</param>
public record MediaMtxPath(string Name, bool Ready, IReadOnlyList<MediaMtxReader> Readers);
