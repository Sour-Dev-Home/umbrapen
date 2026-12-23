#if DEBUG
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// The sign at the top edge of the main monitor while an iPad sees it (ADR 0016). It shows whatever else is quiet,
/// takes no focus, and isn't kept out of screen sharing: the people watching must see it too. A new one each time,
/// because a window says only once that it was drawn.
/// </summary>
internal sealed partial class MirrorSign : Window
{
    private const int ExtendedStyle = -20; // GWL_EXSTYLE, winuser.h
    private const nint NeverActive = 0x0800_0000; // WS_EX_NOACTIVATE, winuser.h
    private const int MouseActivate = 0x0021; // WM_MOUSEACTIVATE, winuser.h
    private const nint ClickOnly = 3; // MA_NOACTIVATE, winuser.h
    private const int DisplayChange = 0x007E; // WM_DISPLAYCHANGE, winuser.h
    private const int DpiChange = 0x02E0; // WM_DPICHANGED, winuser.h
    private const uint MainMonitor = 1; // MONITOR_DEFAULTTOPRIMARY, winuser.h
    private const nint OnTop = -1; // HWND_TOPMOST, winuser.h
    private const uint MoveOnly = 0x0001 | 0x0010; // SWP_NOSIZE | SWP_NOACTIVATE, winuser.h

    private readonly WindowModel _model;
    private bool _isLeaving;

    public MirrorSign(WindowModel model)
    {
        InitializeComponent();
        _model = model;
        // On the main monitor from the start. The exact place needs its size.
        (Left, Top) = (0, 0);
        SizeChanged += (_, _) => Place();
    }

    /// <summary>
    /// From now on a sign shows while <see cref="WindowModel.IsMirroring"/> says so. No test calls this: it opens a
    /// window.
    /// </summary>
    public static void Follow(WindowModel model)
    {
        MirrorSign? sign = null;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(WindowModel.IsMirroring))
                return;
            sign?.Leave();
            sign = model.IsMirroring ? new MirrorSign(model) : null;
            sign?.Show();
        };
    }

    /// <summary>
    /// The left edge, in pixels, of a sign in the middle of a monitor. One that is wider begins at the monitor's edge.
    /// </summary>
    internal static int LeftOf(int monitorLeft, int monitorWidth, int signWidth) =>
        monitorLeft + Math.Max(0, (monitorWidth - signWidth) / 2);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var window = new WindowInteropHelper(this).Handle;
        _ = SetWindowLongPtr(window, ExtendedStyle, GetWindowLongPtr(window, ExtendedStyle) | NeverActive);
        HwndSource.FromHwnd(window).AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message is DisplayChange or DpiChange)
            {
                Place();
                // Again after WPF and Windows have moved and scaled it for the change.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, Place);
            }

            if (message != MouseActivate)
                return 0;
            handled = true;
            return ClickOnly;
        });
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        // One that was closed meanwhile doesn't speak for the next one.
        if (_isLeaving)
            return;
        Place();
        _model.SignAppeared();
    }

    // Whoever closes the sign ends what it stands for, and that closes it: not from in here, where WPF forbids it.
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_isLeaving)
            return;
        e.Cancel = true;
        Dispatcher.BeginInvoke(_model.StopMirroring);
    }

    private void Leave()
    {
        _isLeaving = true;
        Close();
    }

    private void OnStop(object sender, RoutedEventArgs e) => _model.StopMirroring();

    /// <summary>
    /// To the top edge of the main monitor, as Windows has it now, and above other windows. In Windows' own pixels, so
    /// that neither WPF's scaling nor a value it keeps from before a change plays a part.
    /// </summary>
    private void Place()
    {
        var window = new WindowInteropHelper(this).Handle;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (window == 0 || !GetWindowRect(window, out var sign)
            || !GetMonitorInfo(MonitorFromPoint(default, MainMonitor), ref monitor))
        {
            return;
        }

        var all = monitor.All;
        _ = SetWindowPos(
            window, OnTop, LeftOf(all.Left, all.Right - all.Left, sign.Right - sign.Left), all.Top, 0, 0, MoveOnly);
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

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
