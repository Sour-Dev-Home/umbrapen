using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>The pen's feel, pressure curve and drawing area. Its data is a <see cref="PenModel"/>.</summary>
internal sealed partial class PenPage : UserControl
{
    // The thumb that last began a drag, to let go of the mouse when the drag is given up.
    private Thumb? _dragged;

    // Reads the live pressure, only while the page is shown: about every second picture of a 60 Hz screen.
    private readonly DispatcherTimer _pressing = new() { Interval = TimeSpan.FromMilliseconds(33) };

    public PenPage()
    {
        InitializeComponent();
        _pressing.Tick += (_, _) => Model.RefreshPressing();
    }

    private PenModel Model => (PenModel)DataContext;

    private void OnSize(object sender, RoutedEventArgs e)
    {
        var size = double.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);
        Glide(() => Model.ChooseSize(size));
    }

    private void OnFill(object sender, RoutedEventArgs e) => Glide(Model.FillIPad);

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
        if (e.Key != Key.Escape || !(Model.IsDragging || Model.IsDraggingCurve))
            return;
        e.Handled = true;
        Model.EndDrag(keep: false);
        Model.EndCurveDrag(keep: false);
        _dragged?.CancelDrag();
    }

    private void OnShownOrHidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        _pressing.IsEnabled = IsVisible;
        // At once, because a dot from before the page was hidden is old.
        if (IsVisible)
            Model.RefreshPressing();
    }

    // The thumb inside a slider.
    private void OnCurveDragStarted(object sender, DragStartedEventArgs e)
    {
        _dragged = (Thumb)e.OriginalSource;
        Model.BeginCurveDrag(Enum.Parse<CurvePart>((string)((FrameworkElement)sender).Tag));
    }

    private void OnCurveDragged(object sender, DragCompletedEventArgs e) => Model.EndCurveDrag(keep: !e.Canceled);

    private void OnLineDragStarted(object sender, DragStartedEventArgs e)
    {
        _dragged = CurveThumb;
        // The thumb covers the edge around the picture too.
        var edge = (Thickness)FindResource("CurveEdge");
        if (LineAt(new Point(e.HorizontalOffset - edge.Left, e.VerticalOffset - edge.Top)) is { } at)
            Model.HoldLine(at);
    }

    // The thumb stays where it is, so each event says how far the mouse is from where the drag began.
    private void OnLineDrag(object sender, DragDeltaEventArgs e) =>
        Model.PullPoint(e.HorizontalChange / CurvePicture.Width, -e.VerticalChange / CurvePicture.Height);

    private void OnLineDragged(object sender, DragCompletedEventArgs e)
    {
        var isPointHeld = Model.IsDraggingCurve;
        Model.EndCurveDrag(keep: !e.Canceled);
        // The arrow keys go on with the point that was dragged.
        if (isPointHeld && !e.Canceled)
            FocusPoint();
    }

    private void OnLineMouseMove(object sender, MouseEventArgs e)
    {
        if (!CurveThumb.IsDragging)
            CurveThumb.Cursor = LineAt(e.GetPosition(CurvePicture)) is null ? null : Cursors.Hand;
    }

    private void OnPointDragStarted(object sender, DragStartedEventArgs e)
    {
        _dragged = (Thumb)sender;
        Model.HoldPoint(PointOf(sender));
    }

    // The point moves with the mouse, so each event says how far the mouse is from where the point is now.
    private void OnPointDrag(object sender, DragDeltaEventArgs e) =>
        Model.PullPointOn(e.HorizontalChange / CurvePicture.Width, -e.VerticalChange / CurvePicture.Height);

    private void OnPointRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Model.RemovePoint(PointOf(sender));
    }

    private void OnPointFocused(object sender, KeyboardFocusChangedEventArgs e) => Model.SelectPoint(PointOf(sender));

    private void OnCurveKeyDown(object sender, KeyEventArgs e)
    {
        var count = Model.Handles.Count;
        if (!Model.CurveKey(e.Key))
            return;
        // Handled, so that the key doesn't also scroll the page or move the focus.
        e.Handled = true;
        if (Model.Handles.Count != count)
            FocusPoint();
    }

    private static int PointOf(object sender) => ((CurveHandle)((FrameworkElement)sender).DataContext).Index;

    private double? LineAt(Point place) => CurvePicture.LineAt(place, (double)FindResource("CurveLineReach"));

    // Gives the keyboard to the selected point, or to the line when there is none.
    private void FocusPoint()
    {
        // A new point has no thumb before this.
        CurvePoints.UpdateLayout();
        var place = CurvePoints.ItemContainerGenerator.ContainerFromIndex(Model.SelectedPoint);
        var thumb = place is null ? CurveThumb : (Thumb)VisualTreeHelper.GetChild(place, 0);
        thumb.Focus();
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
