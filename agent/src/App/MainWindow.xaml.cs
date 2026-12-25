using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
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
        InitializeComponent();
        _model = model;
        DataContext = model;
        model.PropertyChanged += OnModelChanged;
        model.Noticed += () => ScrollTo(NoticeCard);
        model.Captures.Apply = KeepOut;
        IsVisibleChanged += (_, _) => AwaitFrames();
        StateChanged += (_, _) => AwaitFrames();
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
        if (e.PropertyName == nameof(WindowModel.SaveText) && _model.SaveText is not null)
            ScrollTo(SaveLine);
        if (e.PropertyName != nameof(WindowModel.Page))
            return;
        AwaitFrames();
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

    // What is new to tell stands above the list, which may be scrolled far down.
    private void ScrollTo(FrameworkElement part)
    {
        HomeScroll.UpdateLayout();
        HomeScroll.ScrollToVerticalOffset(part.TransformToAncestor((Visual)HomeScroll.Content).Transform(default).Y);
    }

    // Enter must never let a stranger in, whatever had the focus before.
    private void FocusDeny()
    {
        if (_model.Page == WindowPage.Question)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(Deny));
        FocusCancel();
    }

    // Mirroring exists in development builds only (MainWindow.Mirroring.cs). In a release these calls are gone.
    partial void AddMirroring();

    partial void FocusCancel();

    private void OnPause(object sender, RoutedEventArgs e) => _model.SetPaused(!_model.IsPaused);

    private void OnAdd(object sender, RoutedEventArgs e) => _model.AddDevice();

    private void OnConnect(object sender, RoutedEventArgs e)
    {
        _model.ConnectDevice();
        HomeScroll.ScrollToTop();
    }

    private void OnStopWaiting(object sender, RoutedEventArgs e) => _model.StopWaiting();

    // A fixed address of Windows' own settings app.
    private void OnNetworkSettings(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true })?.Dispose();

    private void OnHome(object sender, RoutedEventArgs e) => _model.GoHome();

    private void OnPen(object sender, RoutedEventArgs e) => _model.OpenPen();

    private void OnReport(object sender, RoutedEventArgs e) => _model.OpenReport();

    private void OnAllow(object sender, RoutedEventArgs e) => _model.Answer(allow: true);

    private void OnDeny(object sender, RoutedEventArgs e) => _model.Answer(allow: false);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        var device = (DeviceRow)((FrameworkElement)sender).DataContext;
        if (!_model.MayRemove(device))
            return;
        var answer = MessageBox.Show(
            this,
            $"Remove {device.Name}? It can't control the pen until you pair it again.",
            "Umbrapen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
            _model.Remove(device);
    }
}
