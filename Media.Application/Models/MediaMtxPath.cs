namespace Media.Application.Models;

/// <summary>
/// State of a path of MediaMTX.
/// </summary>
/// <param name="Name">Name of the path, e.g. live/{id}.</param>
/// <param name="Ready">Whether the source of the path sends.</param>
/// <param name="Readers">Number of readers of the path.</param>
public record MediaMtxPath(string Name, bool Ready, int Readers);
