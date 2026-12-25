#if DEBUG
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// The sign at the top edge of the main monitor while an iPad sees it, or may again without a question (ADR 0016): it
/// stays while the pictures are paused and while a lost iPad may come back, and then says so. It shows whatever else is
/// quiet and takes no focus. Since 2026-12-25, by the maintainer's decision, it is kept out of every capture
/// (<see cref="CaptureShield"/>), because it covered the picture on the iPad: so people in a call or a recording don't
/// see it either, and the person at the PC has to tell them. A new one each time, because a window says only once that
/// it was drawn. It looks after itself, and the model decides what a fault ends.
/// </summary>
internal sealed partial class MirrorSign : Window
{
    private const int MouseActivate = 0x0021; // WM_MOUSEACTIVATE, winuser.h
    private const nint ClickOnly = 3; // MA_NOACTIVATE, winuser.h
    private const int DisplayChange = 0x007E; // WM_DISPLAYCHANGE, winuser.h
    private const int DpiChange = 0x02E0; // WM_DPICHANGED, winuser.h

    // As often as the window catches up with the server: a sign that is gone is noticed within about that time.
    private static readonly TimeSpan LookPeriod = TimeSpan.FromMilliseconds(250);

    private readonly WindowModel _model;
    private readonly Func<nint, SignFacts> _read;
    private readonly DispatcherTimer _looks;
    private bool _isDrawn;
    private bool _isLeaving;

    /// <param name="model">What the sign speaks for.</param>
    /// <param name="read">What Windows says about the sign's window. Null asks Windows.</param>
    public MirrorSign(WindowModel model, Func<nint, SignFacts>? read = null)
    {
        InitializeComponent();
        Card.DataContext = model;
        (_model, _read) = (model, read ?? SignWindow.Read);
        _looks = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = LookPeriod };
        _looks.Tick += (_, _) =>
        {
            // First as it is. Then above whatever came on top meanwhile.
            Look();
            Place();
        };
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
        SignWindow.NeverActivate(window);
        // Before it is first shown. When Windows refuses, the sign is in the pictures: it holds no secret.
        _ = CaptureShield.TrySet(window, keepOut: true);
        HwndSource.FromHwnd(window).AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message is DisplayChange or DpiChange)
            {
                _model.ScreenChanged();
                Place();
                // Again after WPF and Windows have moved and scaled it for the change.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, PlaceAndLook);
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
        _isDrawn = true;
        PlaceAndLook();
        // That look may have closed it.
        if (!_isLeaving)
            _looks.Start();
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
        _looks.Stop();
        Close();
    }

    private void OnStop(object sender, RoutedEventArgs e) => _model.StopMirroring();

    private void Place() => SignWindow.Place(new WindowInteropHelper(this).Handle);

    private void PlaceAndLook()
    {
        Place();
        Look();
    }

    /// <summary>Tells the model what is wrong with the sign, or that nothing is. Not before it was drawn.</summary>
    private void Look()
    {
        if (_isDrawn && !_isLeaving)
            _model.SignLooked(_read(new WindowInteropHelper(this).Handle).Fault);
    }
}
#endif
