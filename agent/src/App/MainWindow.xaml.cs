using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>The agent's only window. Closing it hides it; the tray icon stays.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly WindowModel _model;

    public MainWindow(WindowModel model)
    {
        Look.Follow(this);
        InitializeComponent();
        FitInto(SystemParameters.WorkArea.Size);
        _model = model;
        DataContext = model;
        model.PropertyChanged += OnModelChanged;
        model.Captures.Apply = KeepOut;
        IsVisibleChanged += (_, _) => AwaitFrames();
        StateChanged += (_, _) => AwaitFrames();
        // The text size may have changed in Windows' settings meanwhile.
        Activated += (_, _) => Look.Refresh();
        CaptionColour.Follow(this, Ground);
        AddMirroring();
    }

    // The handle is made here if there is none yet: the setting must be on before the window is first shown.
    private bool KeepOut(bool keepOut) =>
        CaptureShield.TrySet(new WindowInteropHelper(this).EnsureHandle(), keepOut);

    // Frames are asked for only while they count: asking may make WPF draw all the time [NEEDS VERIFICATION].
    private void AwaitFrames()
    {
        CompositionTarget.Rendering -= OnFrame;
        if (!IsOnScreen)
            _model.Captures.Frame(isOnScreen: false);
        else if (_model.Captures.AwaitsFrames)
            CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        _model.Captures.Frame(IsOnScreen);
        if (!_model.Captures.AwaitsFrames)
            CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>Whether the app ends, so that closing the window really closes it.</summary>
    public bool IsQuitting { get; set; }

    /// <summary>Whether the user can see it, unless another window covers it.</summary>
    public bool IsOnScreen => IsVisible && WindowState != WindowState.Minimized;

    /// <summary>The user closed the window, and the app goes on.</summary>
    public event Action? Hidden;

    /// <summary>Shows the window in front of the others.</summary>
    public void Open()
    {
        if (!IsActive)
        {
            _model.Reappeared();
            FocusDeny();
        }

        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        // Windows may refuse the line above when another program is in front. This still puts the window on top.
        Topmost = true;
        Topmost = false;
    }

    /// <summary>
    /// Makes the window small enough for this much of the screen: at 225 % scaling, a monitor of 1920 x 1080 is lower
    /// than the window's usual least height.
    /// </summary>
    internal void FitInto(Size room)
    {
        (MinWidth, MinHeight) = (Math.Min(MinWidth, room.Width), Math.Min(MinHeight, room.Height));
        (Width, Height) = (Math.Min(Width, room.Width), Math.Min(Height, room.Height));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (IsQuitting)
            return;
        e.Cancel = true;
        // A code that nobody sees any more must not work.
        _model.GoHome();
        Hide();
        Hidden?.Invoke();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WindowModel.Page))
            return;
        AwaitFrames();
        FitQuestion();
        if (!IsVisible)
            return;
        FocusDeny();
        if (SystemParameters.ClientAreaAnimation)
        {
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, (Duration)FindResource("PageFade"))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            });
        }
    }

    private void FocusDeny()
    {
        if (_model.Page == WindowPage.Question)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, QuestionPart.FocusDeny);
        FocusCancel();
    }

    // Mirroring exists in development builds only (MainWindow.Mirroring.cs). In a release these calls are gone.
    partial void AddMirroring();

    partial void FocusCancel();

    partial void FitQuestion();
}
