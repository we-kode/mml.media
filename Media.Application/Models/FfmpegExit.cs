using System.Collections.Generic;

namespace Media.Application.Models;

/// <summary>
/// Result of a finished ffmpeg process.
/// </summary>
/// <param name="ExitCode">Exit code or null, if the process was killed.</param>
/// <param name="Stalled">Whether the process was killed, because it produced no output for too long.</param>
/// <param name="LastLines">Last lines of the error output without credentials.</param>
public record FfmpegExit(int? ExitCode, bool Stalled, IReadOnlyList<string> LastLines);
