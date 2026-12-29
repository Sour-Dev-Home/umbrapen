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
    private const uint WithoutFocus = 0x0010; // SWP_NOACTIVATE, winuser.h
    private const uint PenOrTouchMask = 0xFFFF_FF00;
    private const uint PenOrTouch = 0xFF51_5700;
    private const int DragWidth = 68; // SM_CXDRAG, winuser.h
    private const int DragHeight = 69; // SM_CYDRAG, winuser.h
    private const uint Cloaked = 14; // DWMWA_CLOAKED, dwmapi.h

    public static void NeverActivate(nint window) =>
        _ = SetWindowLongPtr(window, ExtendedStyle, GetWindowLongPtr(window, ExtendedStyle) | NeverActive);

    /// <summary>
    /// Gives the sign its place and its size in one step, above other windows. So a sign at the right edge that grows never
    /// reaches out of the monitor in between. Whether it worked shows in <see cref="Read"/>.
    /// </summary>
    public static void Place(nint window, PenRegion where) =>
        _ = SetWindowPos(window, OnTop, where.Left, where.Top, where.Width, where.Height, WithoutFocus);

    public static SignFacts Read(nint window) => new(
        IsWindowVisible(window),
        IsIconic(window),
        (GetWindowLongPtr(window, ExtendedStyle) & StaysOnTop) != 0,
        DwmGetWindowAttribute(window, Cloaked, out var reasons, sizeof(uint)) >= 0 ? reasons != 0 : null,
        EdgesOf(window),
        Main()?.All);

    /// <summary>The window's edges, or null when Windows doesn't say.</summary>
    public static PenRegion? EdgesOf(nint window) =>
        GetWindowRect(window, out var edges) ? Region(edges) : null;

    /// <summary>The main monitor without the taskbar, or null when Windows doesn't say.</summary>
    public static PenRegion? Room() => Main() is { } main ? main.Work ?? main.All : null;

    /// <summary>Where the pointer was at the last message, and the mark that Windows gave the message.</summary>
    public static ((int X, int Y) At, nint Mark) Pointer()
    {
        var at = GetMessagePos();
        // Both halves are signed: a monitor can lie to the left of the main one or above it.
        return (((short)(at & 0xFFFF), (short)(at >> 16)), GetMessageExtraInfo());
    }

    /// <summary>
    /// Whether a mouse message came from a mouse, and not from a pen or a finger, for which Windows sends some too. Any one
    /// of the three is enough to refuse it.
    /// </summary>
    /// <param name="mark">What Windows says beside the message.</param>
    /// <param name="hasStylusDevice">Whether WPF says that a pen or a finger is behind it.</param>
    /// <param name="isPenInUse">Whether the iPad's pen did anything lately, by our own count.</param>
    // The mark: docs/raw-sources/ms-mouse-messages-of-pen-and-touch.md. Whether Windows marks the messages of the pen
    // that Umbrapen injects is [NEEDS VERIFICATION]. The third holds without it.
    public static bool IsTheMouse(nint mark, bool hasStylusDevice, bool isPenInUse) =>
        ((uint)(long)mark & PenOrTouchMask) != PenOrTouch && !hasStylusDevice && !isPenInUse;

    /// <summary>How far the pointer may move in a click, in each direction. Windows' own numbers.</summary>
    public static (int X, int Y) DragDistance() => (GetSystemMetrics(DragWidth), GetSystemMetrics(DragHeight));

    private static (PenRegion All, PenRegion? Work)? Main()
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(MonitorFromPoint(default, MainMonitor), ref info) && Region(info.All) is { } all
            ? (all, Region(info.Work)) : null;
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

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetMessagePos();

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetMessageExtraInfo();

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
