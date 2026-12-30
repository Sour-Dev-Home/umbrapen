using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The edge of the part that the iPad covers, when <see cref="OutlineRule"/> says so. It takes no focus and no click,
/// and is kept out of pictures of the screen, so that the iPad doesn't see it: there the edge of the glass is the edge.
/// </summary>
internal sealed partial class ViewOutline : Window
{
    private const int ExtendedStyle = -20; // GWL_EXSTYLE, winuser.h

    // [NEEDS VERIFICATION] That a pen goes through such a window as a mouse does. Its middle is empty in any case, and
    // the view never moves during a stroke.
    private const nint ClickThrough = 0x0800_0000 | 0x0000_0020; // WS_EX_NOACTIVATE | WS_EX_TRANSPARENT, winuser.h
    private const nint OnTop = -1; // HWND_TOPMOST, winuser.h
    private const uint WithoutFocus = 0x0010; // SWP_NOACTIVATE, winuser.h
    private const int MainWidth = 0; // SM_CXSCREEN, winuser.h
    private const int MainHeight = 1; // SM_CYSCREEN, winuser.h

    // Fast enough to notice that the fingers began. While the outline moves, each frame looks too.
    private static readonly TimeSpan LookPeriod = TimeSpan.FromMilliseconds(33);

    private bool _isShown;

    // The size it was given, in pixels. Null when it has to be given again.
    private (int Width, int Height)? _covered;

    public ViewOutline() => InitializeComponent();

    /// <summary>
    /// From now on the outline shows when it should. No test calls this: it opens a window. What it gives ends that and
    /// takes the window away. It never throws, because it runs while the app ends after an error.
    /// </summary>
    public static Action Follow(Func<PenView?> view, IClock clock)
    {
        var fade = (Duration)Application.Current.FindResource("OutlineFade");
        ViewOutline? outline = null;
        // Its own frames call it, so its name has to be there before it is.
        OutlineLoop loop = null!;
        loop = new OutlineLoop(
            new OutlineRule((long)fade.TimeSpan.TotalMicroseconds), view, clock,
            () => SystemParameters.ClientAreaAnimation, Turn, AskFrames);
        var looks = new DispatcherTimer { Interval = LookPeriod };
        looks.Tick += (_, _) => loop.Tick();
        looks.Start();
        return Stop;

        void Turn(PenRegion? part, PenView? newest)
        {
            if (part is not null)
                outline ??= new ViewOutline();
            outline?.Turn(part, newest);
        }

        void AskFrames(bool asks)
        {
            if (asks)
                CompositionTarget.Rendering += OnFrame;
            else
                CompositionTarget.Rendering -= OnFrame;
        }

        void OnFrame(object? sender, EventArgs e) => loop.Frame(((RenderingEventArgs)e).RenderingTime);

        void Stop()
        {
            try
            {
                looks.Stop();
                loop.Stop();
                outline?.Close();
            }
#pragma warning disable CA1031 // The pen has to be let go after this, whatever is wrong with the window.
            catch (Exception)
#pragma warning restore CA1031
            {
                // The app ends anyway, and the window with it.
            }
        }
    }

    /// <summary>How large the window is, in pixels.</summary>
    /// <param name="agreed">The monitor that the pen has. It follows a change a moment later.</param>
    /// <param name="now">The main monitor's size now. 0 when Windows doesn't say.</param>
    // One pixel lower than the monitor, so that Windows doesn't take it for a full-screen program [NEEDS VERIFICATION].
    // At the monitor's bottom the line is one pixel thinner for it.
    internal static (int Width, int Height) WindowSize(PenRegion agreed, (int Width, int Height) now) =>
        (Math.Max(1, Math.Min(agreed.Width, now.Width)), Math.Max(1, Math.Min(agreed.Height, now.Height - 1)));

    /// <summary>Pixels of the monitor in the units that WPF draws with, at the monitor's scaling.</summary>
    internal static Rect InUnits(PenRegion part, DpiScale scale) => new(
        part.Left / scale.DpiScaleX, part.Top / scale.DpiScaleY,
        part.Width / scale.DpiScaleX, part.Height / scale.DpiScaleY);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var window = new WindowInteropHelper(this).Handle;
        _ = SetWindowLongPtr(window, ExtendedStyle, GetWindowLongPtr(window, ExtendedStyle) | ClickThrough);
        // When Windows refuses, the iPad sees a line along its edge.
        _ = CaptureShield.TrySet(window, keepOut: true);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // Windows suggests another size then. The next look puts it right.
        _covered = null;
    }

    private void Turn(PenRegion? part, PenView? view)
    {
        var wasShown = _isShown;
        _isShown = part is not null;
        if (part is { } place && view is not null)
        {
            if (!wasShown)
            {
                // Its edge is invisible until it fades in, so nobody sees the window come.
                Show();
                _covered = null;
            }

            Cover(WindowSize(view.Monitor, (GetSystemMetrics(MainWidth), GetSystemMetrics(MainHeight))));
            var units = InUnits(place, VisualTreeHelper.GetDpi(this));
            // A move needs no layout, only a new size does.
            (Offset.X, Offset.Y, Edge.Width, Edge.Height) = (units.Left, units.Top, units.Width, units.Height);
        }

        if (wasShown != _isShown)
            Fade(_isShown ? 1 : 0);
    }

    // The window covers the whole monitor and keeps its size while the outline moves in it: Windows resizes a window at
    // once, and WPF's drawing for the new size came a frame later, so the right and the bottom edge were cut off.
    private void Cover((int Width, int Height) size)
    {
        if (_covered == size)
            return;
        // Before the call, in which the scaling can change.
        _covered = size;
        // The pen's monitor is the main one, and its corner is Windows' 0, 0.
        if (!SetWindowPos(
                new WindowInteropHelper(this).Handle, OnTop, 0, 0, size.Width, size.Height, WithoutFocus))
        {
            // The next look tries again.
            _covered = null;
        }
    }

    private void Fade(double to)
    {
        var fade = new DoubleAnimation(to, SystemParameters.ClientAreaAnimation
            ? (Duration)FindResource("OutlineFade")
            : new Duration(TimeSpan.Zero))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };
        fade.Completed += (_, _) =>
        {
            // Not visible any more: it was closed during the fade.
            if (!_isShown && IsVisible)
                Hide();
        };
        Edge.BeginAnimation(OpacityProperty, fade);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        nint window, nint after, int left, int top, int width, int height, uint flags);
}
