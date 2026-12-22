using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// A Windows timer that lets one waiting thread go at each turn. .NET's own timers follow the system's timer
/// resolution, which is coarser than the watchdog needs; <c>PenTest timer</c> compares them.
/// </summary>
internal sealed class WaitableTimer : WaitHandle
{
    /// <exception cref="Win32Exception">Windows refused.</exception>
    public WaitableTimer(int periodMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodMs);
        var handle = NativeMethods.CreateWaitableTimer(0, 0, NativeMethods.HighResolution, NativeMethods.WaitAndSet);
        if (handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        SafeWaitHandle = handle;

        var firstTurn = -periodMs * TimeSpan.TicksPerMillisecond;
        if (NativeMethods.SetWaitableTimer(handle, firstTurn, periodMs, 0, 0, wakesPc: false))
            return;
        var error = Marshal.GetLastPInvokeError();
        Dispose();
        throw new Win32Exception(error);
    }
}
