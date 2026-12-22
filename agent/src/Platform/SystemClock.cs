using System.Diagnostics;
using Umbrapen.Core;

namespace Umbrapen.Platform;

/// <summary>
/// Time since Windows started, including sleep (raw-sources/windows-clock-timer-dpapi.md), so that a session doesn't
/// outlive a night with the lid closed.
/// </summary>
public sealed class SystemClock : IClock
{
    // Stopwatch reads the performance counter, which counts sleep (same file, "Clock").
    public long NowMicros => Stopwatch.GetElapsedTime(0).Ticks / TimeSpan.TicksPerMicrosecond;
}
