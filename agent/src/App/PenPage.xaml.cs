using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>The pen's feel and its pressure curve. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class PenPage : UserControl
{
    // The thumb that last began a drag, to let go of the mouse when the drag is given up.
    private Thumb? _dragged;

    public PenPage()
    {
        InitializeComponent();
        LivePressing.Follow(this);
    }

    private PenModel Model => Pages.Pen;

    private WindowModel Pages => (WindowModel)DataContext;

    private void OnBack(object sender, RoutedEventArgs e) => Pages.GoHome();

    private void OnPress(object sender, RoutedEventArgs e) => Pages.OpenPenPress();

    private void OnButtons(object sender, RoutedEventArgs e) => Pages.OpenPenButtons();

    private void OnView(object sender, RoutedEventArgs e) => Pages.OpenPenView();

    private void OnReset(object sender, RoutedEventArgs e) => Model.Reset();

    // Before the Back button, which Escape would press otherwise.
    private void OnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !Model.IsDraggingCurve)
            return;
        e.Handled = true;
        Model.EndCurveDrag(keep: false);
        _dragged?.CancelDrag();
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

    // Saved when the key is let go, not at every repeat.
    private void OnKeyUp(object sender, KeyEventArgs e) => Model.Commit();

    private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Model.Commit();
}
