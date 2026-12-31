using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>The first page: whether the pen draws, and what to do. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        foreach (var button in Buttons.Children.OfType<Button>())
            button.IsVisibleChanged += OnButtonShownOrHidden;
        AddMeasurements();
    }

    // Development builds only (HomePage.Measurements.cs): a release has no figures.
    partial void AddMeasurements();

    private WindowModel Model => (WindowModel)DataContext;

    // The page may be scrolled far down. A notice says more, so it stays in view. Later, when the card has its place.
    private void OnKeptOutTold(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (Model.Notice is null)
            KeptOutCard.BringIntoView(new Rect(0, 0, 1, 1));
    });

    // "Pause" turns into "Go on", and "Connect iPad" into "Stop waiting". Who used the keyboard goes on from there.
    private void OnButtonShownOrHidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        var button = (Button)sender;
        if (button.IsVisible || !button.IsKeyboardFocused || !IsVisible)
            return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(NextButton()));
    }

    /// <summary>The first button that is shown and can be pressed.</summary>
    // Not IsVisible, which is false in a page that is only drawn into a picture.
    internal Button? NextButton() => Buttons.Children.OfType<Button>()
        .FirstOrDefault(b => b.Visibility == Visibility.Visible && b.IsEnabled);

    private void OnPause(object sender, RoutedEventArgs e) => Model.PressPause();

    private void OnAdd(object sender, RoutedEventArgs e) => Model.AddDevice();

    private void OnConnect(object sender, RoutedEventArgs e) => Model.ConnectDevice();

    private void OnStopWaiting(object sender, RoutedEventArgs e) => Model.StopWaiting();

    private void OnDevices(object sender, RoutedEventArgs e) => Model.OpenDevices();

    private void OnReport(object sender, RoutedEventArgs e) => Model.OpenReport();

    private void OnPrivacy(object sender, RoutedEventArgs e) => Model.OpenPrivacy();
}
