using Microsoft.Extensions.Internal;
using System;

namespace Media.Test;

/// <summary>
/// Clock of a memory cache, which tests move forward.
/// </summary>
public class CacheClock : ISystemClock
{
  public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
}
