using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The sign on the main monitor while an iPad sees it, or may again without a question (ADR 0016): it stays while the
/// pictures are paused and while a lost iPad may come back, and then says so. It shows whatever else is quiet and takes
/// no focus. Since 2026-12-25, by the maintainer's decision, it is kept out of every capture
/// (<see cref="CaptureShield"/>), because it covered the picture on the iPad: so people in a call or a recording don't
/// see it either, and the person at the PC has to tell them. Since 2026-12-28 it gives way to what lies behind it: the
/// mouse can move it (<see cref="SignMove"/>), and after a few seconds only its icon and "Stop" are left
/// (<see cref="SignOpening"/>). A new one each time, because a window says only once that it was drawn. It looks after
/// itself, and the model decides what a fault ends.
/// </summary>
internal sealed partial class MirrorSign : Window
{
    private const int MouseActivate = 0x0021; // WM_MOUSEACTIVATE, winuser.h
    private const nint ClickOnly = 3; // MA_NOACTIVATE, winuser.h
    private const int DisplayChange = 0x007E; // WM_DISPLAYCHANGE, winuser.h
    private const int DpiChange = 0x02E0; // WM_DPICHANGED, winuser.h

    // As often as the window catches up with the server: a sign that is gone is noticed within about that time.
    private static readonly TimeSpan LookPeriod = TimeSpan.FromMilliseconds(250);

    // The icon near the clock, in each of its sizes. Decoded once, and frozen.
    private static readonly Lazy<IReadOnlyList<BitmapFrame>> Marks = new(LoadMarks);

    private readonly WindowModel _model;
    private readonly Func<nint, SignFacts> _read;
    private readonly SignFile? _file;
    private readonly SignOpening _opening = new();
    private readonly SignMove _move;
    private readonly DispatcherTimer _looks;
    private bool _isDrawn;
    private bool _isLeaving;
    private bool _isOpen = true;

    // What its content needs now, and how wide it was when it was open last, in WPF's units.
    private SignSize _size = new(1, 1, 1);
    private double _openWidth;

    // The room and the scaling that it was made for.
    private (PenRegion Room, double Scale) _fitted;

    // Where it was put last. A sign that is somewhere else at a look was moved by someone else.
    private PenRegion? _asked;

    /// <param name="model">What the sign speaks for.</param>
    /// <param name="read">What Windows says about the sign's window. Null asks Windows.</param>
    /// <param name="file">Remembers where the user put it. Null: the middle, and nothing is remembered.</param>
    public MirrorSign(WindowModel model, Func<nint, SignFacts>? read = null, SignFile? file = null)
    {
        InitializeComponent();
        Card.DataContext = model;
        (_model, _read, _file, _move) = (model, read ?? SignWindow.Read, file, new(file?.Place ?? SignPlace.Middle));
        (IsPointedAt, TakeMouse) = (() => IsMouseOver, Card.CaptureMouse);
        _looks = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = LookPeriod };
        _looks.Tick += (_, _) => Tick();
        // On the main monitor from the start. The exact place needs its size.
        (Left, Top) = (0, 0);
        model.PropertyChanged += OnModelChanged;
        SetWords();
        _opening.ShowWords(NowUs);
        Arrange(isOpen: true);
    }

    /// <summary>Whether the pointer is on it. A test sets it.</summary>
    internal Func<bool> IsPointedAt { get; set; }

    /// <summary>Whether it shows its words, or only the icon and "Stop".</summary>
    internal bool IsOpen => _isOpen;

    private long NowUs => _model.Guard.NowUs;

    private nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>
    /// From now on a sign shows while <see cref="WindowModel.IsMirroring"/> says so. No test calls this: it opens a
    /// window.
    /// </summary>
    public static void Follow(WindowModel model, SignFile file)
    {
        MirrorSign? sign = null;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(WindowModel.IsMirroring))
                return;
            sign?.Leave();
            sign = model.IsMirroring ? new MirrorSign(model, file: file) : null;
            sign?.Show();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var window = Handle;
        SignWindow.NeverActivate(window);
        // Before it is first shown. When Windows refuses, the sign is in the pictures: it holds no secret.
        _ = CaptureShield.TrySet(window, keepOut: true);
        HwndSource.FromHwnd(window).AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message is DisplayChange or DpiChange)
            {
                _model.ScreenChanged();
                Place();
                // Again after WPF and Windows have moved and scaled it for the change, at a look that comes first too.
                _fitted = default;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, PlaceAndLook);
            }

            if (message != MouseActivate)
                return 0;
            handled = true;
            return ClickOnly;
        });
        // Before it is first shown.
        Fit();
        Place();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        // One that was closed meanwhile doesn't speak for the next one.
        if (_isLeaving)
            return;
        _isDrawn = true;
        _opening.ShowWords(NowUs);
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

    private static List<BitmapFrame> LoadMarks()
    {
        using var file = typeof(MirrorSign).Assembly.GetManifestResourceStream("tray-connected.ico")!;
        var marks = BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        return [.. marks.OrderBy(mark => mark.PixelWidth)];
    }

    private void Leave()
    {
        _isLeaving = true;
        _looks.Stop();
        CompositionTarget.Rendering -= OnFrame;
        _model.PropertyChanged -= OnModelChanged;
        Close();
    }

    private void OnStop(object sender, RoutedEventArgs e) => _model.StopMirroring();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WindowModel.MirrorSignText))
            return;
        SetWords();
        _opening.ShowWords(NowUs);
        OpenOrShrink();
        Fit();
        Place();
    }

    /// <summary>Four times a second. A test calls it.</summary>
    internal void Tick()
    {
        // First as it is. Only when the monitor has changed, and Windows may have made the sign larger than it on the
        // way, does it get its place before the look.
        if (HasNewMonitor())
            PlaceAndLook();
        else
            Look();
        if (_isLeaving)
            return;
        OpenOrShrink();
        Fit();
        Place();
    }

    /// <summary>
    /// Takes the form that it should have now. The size changes at once and together with the place: a slower change would
    /// need another size of the window for each picture. The iPad's pen keeps an open sign open, but doesn't open a small
    /// one: a pen hovers right before it touches, and WPF keeps the pointer's place inside the window, not on the screen.
    /// After the left edge moved, the press went beside "Stop", and only a second tap stopped the picture (ADR 0016).
    /// </summary>
    private void OpenOrShrink()
    {
        var isInUse = IsPointedAt() || _move.IsHeld || Stop.IsPressed;
        var isOpen = _opening.IsOpen(NowUs, isInUse && (_isOpen || !_model.Guard.IsPenInUse()));
        if (isOpen == _isOpen)
            return;
        Arrange(isOpen);
        Fit();
        Place();
    }

    // Not by a binding: WPF may come to that only after the sign was sized and shown.
    private void SetWords()
    {
        Words.Text = _model.MirrorSignText;
        System.Windows.Automation.AutomationProperties.SetName(this, Words.Text);
    }

    private void Arrange(bool isOpen)
    {
        _isOpen = isOpen;
        Words.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
        Stop.Content = isOpen ? "Stop (Ctrl+Alt+P)" : "Stop";
        // The small one shows no words, so its icon has them as its name. No tooltip: that would be a window of its own,
        // which captures show, and pointing at the sign opens it anyway.
        System.Windows.Automation.AutomationProperties.SetName(Mark, isOpen ? "Umbrapen" : _model.MirrorSignText);
        var isAtRightEnd = _move.Place.KeepsRightEnd;
        DockPanel.SetDock(Stop, isAtRightEnd ? Dock.Right : Dock.Left);
        Stop.SetResourceReference(MarginProperty, isAtRightEnd ? "SignGapLeft" : "SignGapRight");
    }

    /// <summary>
    /// How large the content has to be on the monitor as it is now. Never wider than that: then the words take more lines.
    /// Not WPF's own way (SizeToContent), which changes the size first and lets the sign be moved only afterwards.
    /// </summary>
    private void Fit()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (SignWindow.Room() is not { } room)
            return;
        if ((room, scale) != _fitted)
        {
            _fitted = (room, scale);
            // Less one, because WPF rounds up to whole pixels.
            Card.MaxWidth = Math.Floor(room.Width / scale) - 1;
            var pixels = (int)Math.Round(Mark.Width * scale);
            Mark.Source = Marks.Value.FirstOrDefault(mark => mark.PixelWidth >= pixels) ?? Marks.Value[^1];
        }

        // Or the card wouldn't know yet that something in it has changed. Without a change it costs next to nothing.
        UpdateLayout();
        Card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (_isOpen)
            _openWidth = Card.DesiredSize.Width;
        _size = new(Pixels(Card.DesiredSize.Width), Pixels(Card.DesiredSize.Height), Pixels(_openWidth));

        // Up to a whole pixel, but not because of the last digit of a number that is whole already.
        int Pixels(double units) => Math.Max(1, (int)Math.Ceiling((units * scale) - 0.01));
    }

    /// <summary>Whether the monitor has another room or scaling than the sign was made for.</summary>
    private bool HasNewMonitor() =>
        SignWindow.Room() is { } room && (room, VisualTreeHelper.GetDpi(this).DpiScaleX) != _fitted;

    /// <summary>To where it belongs now, in the size that it needs now, above whatever came on top meanwhile.</summary>
    private void Place()
    {
        if (Handle == 0 || SignWindow.Room() is not { } room)
            return;
        var (x, y) = _move.CornerIn(room, _size, NowUs);
        var where = new PenRegion(x, y, _size.Width, _size.Height);
        _asked = where;
        SignWindow.Place(Handle, where);
    }

    private void PlaceAndLook()
    {
        Fit();
        Place();
        Look();
    }

    /// <summary>Tells the model what is wrong with the sign, or that nothing is. Not before it was drawn.</summary>
    private void Look()
    {
        if (_isDrawn && !_isLeaving)
            _model.SignLooked((_read(Handle) with { Asked = _asked }).Fault);
    }
}
