using System.Diagnostics;
using Umbrapen.Core;

namespace Umbrapen.Platform;

/// <summary>
/// Time since Windows started, including sleep (raw-sources/windows-clock-timer-dpapi.md), so that a session doesn't
/// outlive a night with the lid closed.
/// </summary>
public sealed class SystemClock : IClock
{
    // [NEEDS VERIFICATION] That Stopwatch reads the performance counter, which counts sleep.
    public long NowMicros => Stopwatch.GetElapsedTime(0).Ticks / TimeSpan.TicksPerMicrosecond;
}
