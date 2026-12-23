#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// What the sign asks of Windows: to be put in its place, and what became of it. All in Windows' own pixels, so that
/// neither WPF's scaling nor a value it keeps from before a change plays a part.
/// </summary>
internal static partial class SignWindow
{
    private const int ExtendedStyle = -20; // GWL_EXSTYLE, winuser.h
    private const nint NeverActive = 0x0800_0000; // WS_EX_NOACTIVATE, winuser.h
    private const nint StaysOnTop = 0x0000_0008; // WS_EX_TOPMOST, winuser.h
    private const uint MainMonitor = 1; // MONITOR_DEFAULTTOPRIMARY, winuser.h
    private const nint OnTop = -1; // HWND_TOPMOST, winuser.h
    private const uint MoveOnly = 0x0001 | 0x0010; // SWP_NOSIZE | SWP_NOACTIVATE, winuser.h
    private const uint Cloaked = 14; // DWMWA_CLOAKED, dwmapi.h

    public static void NeverActivate(nint window) =>
        _ = SetWindowLongPtr(window, ExtendedStyle, GetWindowLongPtr(window, ExtendedStyle) | NeverActive);

    /// <summary>
    /// To the middle of the main monitor's top edge, as Windows has it now, and above other windows. Whether it worked
    /// shows in <see cref="Read"/>.
    /// </summary>
    public static void Place(nint window)
    {
        if (window == 0 || EdgesOf(window) is not { } sign || Main() is not { } all)
            return;
        _ = SetWindowPos(window, OnTop, MirrorSign.LeftOf(all.Left, all.Width, sign.Width), all.Top, 0, 0, MoveOnly);
    }

    public static SignFacts Read(nint window) => new(
        IsWindowVisible(window),
        IsIconic(window),
        (GetWindowLongPtr(window, ExtendedStyle) & StaysOnTop) != 0,
        DwmGetWindowAttribute(window, Cloaked, out var reasons, sizeof(uint)) >= 0 ? reasons != 0 : null,
        EdgesOf(window),
        Main());

    private static PenRegion? EdgesOf(nint window) =>
        GetWindowRect(window, out var edges) ? Region(edges) : null;

    private static PenRegion? Main()
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(MonitorFromPoint(default, MainMonitor), ref info) ? Region(info.All) : null;
    }

    private static PenRegion? Region(Edges edges) => edges.Right > edges.Left && edges.Bottom > edges.Top
        ? new PenRegion(edges.Left, edges.Top, edges.Right - edges.Left, edges.Bottom - edges.Top)
        : null;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out uint value, uint size);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Edges edges);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint MonitorFromPoint(PixelPoint point, uint otherwise);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>POINT, windef.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PixelPoint(int X, int Y);

    /// <summary>RECT, windef.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Edges(int Left, int Top, int Right, int Bottom);

    /// <summary>MONITORINFO, winuser.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Edges All;
        public Edges Work;
        public uint Flags;
    }
}
#endif
