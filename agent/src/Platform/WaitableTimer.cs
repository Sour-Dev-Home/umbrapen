using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// A Windows timer that lets one waiting thread go at each turn. .NET's own timers follow the system's timer
/// resolution, which is coarser than the watchdog needs; <c>PenTest timer</c> compares them.
/// </summary>
public sealed class WaitableTimer : WaitHandle
{
    /// <summary>A timer without turns, until <see cref="TurnOnceAfter"/> asks for one.</summary>
    /// <exception cref="Win32Exception">Windows refused.</exception>
    public WaitableTimer()
    {
        var handle = NativeMethods.CreateWaitableTimer(0, 0, NativeMethods.HighResolution, NativeMethods.WaitAndSet);
        if (handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        SafeWaitHandle = handle;
    }

    /// <exception cref="Win32Exception">Windows refused.</exception>
    public WaitableTimer(int periodMs)
        : this()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodMs);
        var firstTurn = -periodMs * TimeSpan.TicksPerMillisecond;
        if (NativeMethods.SetWaitableTimer(SafeWaitHandle, firstTurn, periodMs, 0, 0, wakesPc: false))
            return;
        var error = Marshal.GetLastPInvokeError();
        Dispose();
        throw new Win32Exception(error);
    }

    /// <summary>One turn, this many microseconds from now, in place of any that hasn't come. It never waits.</summary>
    /// <returns>Whether Windows took it.</returns>
    public bool TurnOnceAfter(long us) => NativeMethods.SetWaitableTimer(
        SafeWaitHandle, -Math.Max(us, 0) * TimeSpan.TicksPerMicrosecond, periodMs: 0, 0, 0, wakesPc: false);
}
