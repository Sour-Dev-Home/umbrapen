using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Umbrapen.Platform;

/// <summary>
/// Declarations from <c>synchapi.h</c>, <c>wtsapi32.h</c>, <c>winuser.h</c>, <c>netioapi.h</c> and <c>appmodel.h</c>,
/// Windows SDK 10.0.26100.0.
/// </summary>
internal static partial class NativeMethods
{
    public const uint ThisSession = 0xFFFF_FFFF; // WTS_CURRENT_SESSION
    public const int SessionInfoEx = 25; // WTSSessionInfoEx
    public const int SessionActive = 0; // WTSActive
    public const int SessionUnlocked = 1; // WTS_SESSIONSTATE_UNLOCK
    public const int DesktopTakesInput = 6; // UOI_IO

    public const uint HighResolution = 0x2; // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION
    public const uint WaitAndSet = 0x0010_0002; // SYNCHRONIZE | TIMER_MODIFY_STATE

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial SafeWaitHandle CreateWaitableTimer(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int GetCurrentPackageFullName(ref uint length, [Out] char[] name);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int GetCurrentPackageFamilyName(ref uint length, [Out] char[] family);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int GetCurrentPackagePath(ref uint length, [Out] char[] path);

    // Not in kernel32.dll (tried: docs/raw-sources/ms-routes-networks-and-package-signature.md).
    [LibraryImport("api-ms-win-appmodel-runtime-l1-1-1.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int GetStagedPackageOrigin(string fullName, out int origin);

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

    /// <param name="server">0: this PC.</param>
    /// <param name="session">The session.</param>
    /// <param name="kind">What to ask.</param>
    /// <param name="info">The answer, for <see cref="FreeSession"/>.</param>
    /// <param name="bytes">Its size.</param>
    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QuerySession(nint server, uint session, int kind, out nint info, out int bytes);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial void FreeSession(nint info);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint GetCurrentThreadId();

    /// <summary>The handle belongs to the thread, so nobody closes it.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial nint GetThreadDesktop(uint thread);

    [LibraryImport("user32.dll", EntryPoint = "GetUserObjectInformationW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetDesktopInfo(nint desktop, int kind, out int value, int bytes, out int needed);

    /// <param name="family">Which routes.</param>
    /// <param name="table">
    /// The list, for <see cref="FreeRoutes"/>, when the answer is 0. It starts with a 32-bit count.
    /// </param>
    [LibraryImport("iphlpapi.dll", EntryPoint = "GetIpForwardTable2")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint GetRoutes(ushort family, out nint table);

    [LibraryImport("iphlpapi.dll", EntryPoint = "FreeMibTable")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial void FreeRoutes(nint table);

    /// <param name="level">How much to ask.</param>
    /// <param name="row">With the adapter's index; Windows fills in the rest when the answer is 0.</param>
    [LibraryImport("iphlpapi.dll", EntryPoint = "GetIfEntry2Ex")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint GetAdapter(int level, ref AdapterRow row);

    /// <summary><c>MIB_IF_ROW2</c>, with the fields that are used. Windows writes all of its 1,352 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 1352)]
    public struct AdapterRow
    {
        /// <summary>Stays 0, so that Windows goes by the index.</summary>
        [FieldOffset(0)]
        public ulong Luid;

        [FieldOffset(8)]
        public int Index;

        /// <summary><c>IF_OPER_STATUS</c>, with the same numbers as .NET's.</summary>
        [FieldOffset(1156)]
        public int Status;
    }

    /// <summary>The first row's place in the list: rows hold a 64-bit number, so they start 8 bytes in.</summary>
    public const int FirstRouteAt = 8;

    /// <summary><c>MIB_IPFORWARD_ROW2</c>, with the fields that are read.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 104)]
    public struct RouteRow
    {
        [FieldOffset(8)]
        public int AdapterIndex;

        [FieldOffset(12)]
        public ushort Family;

        /// <summary>As on the network: the first byte first.</summary>
        [FieldOffset(16)]
        public uint Destination;

        [FieldOffset(40)]
        public byte PrefixLength;
    }

    /// <summary>
    /// The start of <c>WTSINFOEXW</c>. Its data holds 64-bit times, so it begins 8 bytes in, after the level.
    /// </summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct SessionInfo
    {
        [FieldOffset(0)]
        public int Level;

        [FieldOffset(12)]
        public int State;

        [FieldOffset(16)]
        public int Flags;
    }
}
