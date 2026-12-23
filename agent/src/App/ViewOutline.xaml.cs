using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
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

    // Fast enough to follow the fingers. The rest of the window is asked for far less often.
    private static readonly TimeSpan LookPeriod = TimeSpan.FromMilliseconds(33);

    private PenRegion? _place;

    public ViewOutline() => InitializeComponent();

    /// <summary>From now on the outline shows when it should. No test calls this: it opens a window.</summary>
    public static DispatcherTimer Follow(Func<PenView?> view, IClock clock)
    {
        var rule = new OutlineRule();
        ViewOutline? outline = null;
        var looks = new DispatcherTimer { Interval = LookPeriod };
        looks.Tick += (_, _) =>
        {
            var part = rule.Look(view(), clock.NowMicros);
            if (part is not null)
                outline ??= new ViewOutline();
            outline?.Turn(part);
        };
        looks.Start();
        return looks;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var window = new WindowInteropHelper(this).Handle;
        _ = SetWindowLongPtr(window, ExtendedStyle, GetWindowLongPtr(window, ExtendedStyle) | ClickThrough);
        // When Windows refuses, the iPad sees a line along its edge.
        _ = CaptureShield.TrySet(window, keepOut: true);
    }

    private void Turn(PenRegion? part)
    {
        if (part == _place)
            return;
        var wasShown = _place is not null;
        _place = part;
        if (part is { } place)
        {
            // It is invisible until it fades in, so nobody sees it jump to its place.
            Show();
            _ = SetWindowPos(
                new WindowInteropHelper(this).Handle, OnTop, place.Left, place.Top, place.Width, place.Height,
                WithoutFocus);
        }

        if (wasShown != part is not null)
            Fade(part is not null ? 1 : 0);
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
            if (_place is null)
                Hide();
        };
        Edge.BeginAnimation(OpacityProperty, fade);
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
    private static partial bool SetWindowPos(
        nint window, nint after, int left, int top, int width, int height, uint flags);
}
