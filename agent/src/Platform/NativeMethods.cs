using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Umbrapen.Platform;

/// <summary>Declarations from <c>synchapi.h</c>, Windows SDK 10.0.26100.0.</summary>
internal static partial class NativeMethods
{
    public const uint HighResolution = 0x2; // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION
    public const uint WaitAndSet = 0x0010_0002; // SYNCHRONIZE | TIMER_MODIFY_STATE

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial SafeWaitHandle CreateWaitableTimer(nint attributes, nint name, uint flags, uint access);

    /// <param name="timer">The timer.</param>
    /// <param name="dueTime">The first turn, in 100 ns; negative means from now.</param>
    /// <param name="periodMs">The time between later turns.</param>
    /// <param name="onCompletion">Not used: 0.</param>
    /// <param name="argument">Not used: 0.</param>
    /// <param name="wakesPc">Whether it wakes the PC from sleep.</param>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWaitableTimer(
        SafeWaitHandle timer,
        in long dueTime,
        int periodMs,
        nint onCompletion,
        nint argument,
        [MarshalAs(UnmanagedType.Bool)] bool wakesPc);
}
