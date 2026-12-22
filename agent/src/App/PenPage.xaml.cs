using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Umbrapen.App;

/// <summary>The pen's feel and drawing area. Its data is a <see cref="PenModel"/>.</summary>
internal sealed partial class PenPage : UserControl
{
    // The thumb that last began a drag, to let go of the mouse when the drag is given up.
    private Thumb? _dragged;

    public PenPage() => InitializeComponent();

    private PenModel Model => (PenModel)DataContext;

    private void OnSize(object sender, RoutedEventArgs e)
    {
        var size = double.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);
        Glide(() => Model.ChooseSize(size));
    }

    private void OnReset(object sender, RoutedEventArgs e) => Glide(Model.Reset);

    // A button makes the frame jump, so it glides there. A drag or a key already moves it step by step.
    private void Glide(Action change)
    {
        var (left, top, width, height) = (Model.FrameLeft, Model.FrameTop, Model.FrameWidth, Model.FrameHeight);
        change();
        if (!SystemParameters.ClientAreaAnimation)
            return;
        Glide(Canvas.LeftProperty, left);
        Glide(Canvas.TopProperty, top);
        Glide(WidthProperty, width);
        Glide(HeightProperty, height);
    }

    // From where it was to what the binding says now, which holds again afterwards.
    private void Glide(DependencyProperty property, double from) => Frame.BeginAnimation(property, new DoubleAnimation
    {
        From = from,
        Duration = (Duration)FindResource("FrameGlide"),
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        FillBehavior = FillBehavior.Stop,
    });

    private void OnDragStarted(object sender, DragStartedEventArgs e)
    {
        _dragged = (Thumb)sender;
        // A glide under way would hide where the drag puts the frame.
        Frame.BeginAnimation(Canvas.LeftProperty, null);
        Frame.BeginAnimation(Canvas.TopProperty, null);
        Frame.BeginAnimation(WidthProperty, null);
        Frame.BeginAnimation(HeightProperty, null);
        // The corners take no focus, and Escape must reach this page.
        FrameThumb.Focus();
        Model.BeginDrag();
    }

    private void OnDrag(object sender, DragDeltaEventArgs e)
    {
        if (Model.IsDragging)
            Model.Move(e.HorizontalChange / Model.PictureWidth, e.VerticalChange / Model.PictureHeight);
    }

    private void OnCornerDrag(object sender, DragDeltaEventArgs e)
    {
        if (!Model.IsDragging)
            return;
        var corner = (string)((FrameworkElement)sender).Tag;
        Model.PullCorner(
            corner.EndsWith("Left", StringComparison.Ordinal), corner.StartsWith("Top", StringComparison.Ordinal),
            e.HorizontalChange / Model.PictureWidth, e.VerticalChange / Model.PictureHeight);
    }

    private void OnDragged(object sender, DragCompletedEventArgs e) => Model.EndDrag(keep: !e.Canceled);

    // Before the window's Back button, which Escape would press otherwise.
    private void OnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !Model.IsDragging)
            return;
        e.Handled = true;
        Model.EndDrag(keep: false);
        _dragged?.CancelDrag();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Handled, so that the key doesn't also scroll the page or move the focus.
        if (Model.Nudge(e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))
            e.Handled = true;
    }

    // Saved when the key is let go, not at every repeat.
    private void OnKeyUp(object sender, KeyEventArgs e) => Model.Commit();

    private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Model.Commit();

    private void OnSaid(object sender, DataTransferEventArgs e)
    {
        var said = (TextBlock)sender;
        // The messages stand at the top of the page, which can be scrolled away.
        if (said.Text.Length > 0)
            BringIntoView(new Rect(0, 0, 1, 1));
        // A live region speaks only when it says that it changed.
        UIElementAutomationPeer.CreatePeerForElement(said)
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
