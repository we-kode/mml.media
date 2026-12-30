using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// How ffmpeg sends a livestream to MediaMTX.
/// </summary>
/// <param name="Arguments">Arguments of ffmpeg without credentials of the source.</param>
/// <param name="Input">Writes the source into the standard input of ffmpeg, or null if ffmpeg reads the source itself.</param>
/// <param name="Redact">Removes credentials from a line of the error output of ffmpeg.</param>
/// <param name="Release">Releases resources of the plan after ffmpeg exited, or null.</param>
public record PublisherPlan(
  IReadOnlyList<string> Arguments,
  Func<Stream, CancellationToken, Task>? Input,
  Func<string, string> Redact,
  Action? Release = null);
