using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform;

/// <summary>
/// The main monitor as Windows has it now, for mirroring's agreement (ADR 0016). It reads sizes and names, never what
/// is on the screen. Any thread may ask.
/// </summary>
public static partial class MainMonitor
{
    private const uint Primary = 1; // MONITOR_DEFAULTTOPRIMARY, winuser.h
    private const int AllLeft = 76; // SM_XVIRTUALSCREEN, winuser.h
    private const int AllTop = 77; // SM_YVIRTUALSCREEN, winuser.h
    private const uint CurrentMode = uint.MaxValue; // ENUM_CURRENT_SETTINGS, winuser.h
    private const int NameLength = 32; // CCHDEVICENAME, wingdi.h
    private const int QuarterTurnDeg = 90; // dmDisplayOrientation counts quarter turns: DMDO_90 is 1, wingdi.h

    /// <summary>
    /// Null when Windows doesn't say, or when the monitors changed during the reading. It may wait for Windows while
    /// those change [NEEDS VERIFICATION], so the server's tick never calls it.
    /// </summary>
    public static MonitorPlace? Read() => Read(CornerOfAll);

    /// <param name="cornerOfAll">Asked before and after the rest. A test gives one that changes.</param>
    internal static MonitorPlace? Read(Func<(int Left, int Top)> cornerOfAll)
    {
        // First and last: the edges count from the monitor's own corner, so a corner of all from another moment would put
        // them on another monitor.
        var corner = cornerOfAll();
        var info = new MonitorInfo { Size = Unsafe.SizeOf<MonitorInfo>() };
        var mode = new Mode { Size = (ushort)Unsafe.SizeOf<Mode>() };
        if (!GetMonitorInfo(MonitorFromPoint(default, Primary), ref info)
            || info.Right <= info.Left || info.Bottom <= info.Top)
        {
            return null;
        }

        var characters = MemoryMarshal.Cast<ushort, char>((ReadOnlySpan<ushort>)info.Device);
        var end = characters.IndexOf('\0');
        var name = new string(end < 0 ? characters : characters[..end]);
        if (!EnumDisplaySettings(name, CurrentMode, ref mode) || cornerOfAll() != corner)
            return null;
        var edges = new PenRegion(
            info.Left - corner.Left, info.Top - corner.Top, info.Right - info.Left, info.Bottom - info.Top);
        return new MonitorPlace(name, edges, (int)mode.Orientation * QuarterTurnDeg);
    }

    /// <summary>
    /// The upper left corner of all monitors together, in Windows' desktop coordinates, which count from the main
    /// monitor's corner: 0 or less.
    /// </summary>
    internal static (int Left, int Top) CornerOfAll() => (GetSystemMetrics(AllLeft), GetSystemMetrics(AllTop));

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint MonitorFromPoint(PixelPoint point, uint otherwise);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplaySettings(string device, uint which, ref Mode mode);

    /// <summary>POINT, windef.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PixelPoint(int X, int Y);

    [InlineArray(NameLength)]
    private struct DeviceName
    {
        private ushort _first;
    }

    /// <summary>MONITORINFOEXW, winuser.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int WorkLeft;
        public int WorkTop;
        public int WorkRight;
        public int WorkBottom;
        public uint Flags;
        public DeviceName Device;
    }

    /// <summary>The two fields of DEVMODEW, wingdi.h, that are used here, at their places in its 220 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct Mode
    {
        [FieldOffset(68)]
        public ushort Size;

        [FieldOffset(84)]
        public uint Orientation;
    }
}
