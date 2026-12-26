using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Umbrapen.App;

/// <summary>
/// The lightest press that draws, and the press that gives full pressure. Its data is the <see cref="WindowModel"/>.
/// </summary>
internal sealed partial class PenPressPage : UserControl
{
    // The slider's thumb that last began a drag, to let go of the mouse when the drag is given up.
    private Thumb? _dragged;

    public PenPressPage()
    {
        InitializeComponent();
        LivePressing.Follow(this);
    }

    private PenModel Model => ((WindowModel)DataContext).Pen;

    private void OnBack(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).OpenPen();

    private void OnDragStarted(object sender, DragStartedEventArgs e)
    {
        _dragged = (Thumb)e.OriginalSource;
        Model.BeginCurveDrag(Enum.Parse<CurvePart>((string)((FrameworkElement)sender).Tag));
    }

    private void OnDragged(object sender, DragCompletedEventArgs e) => Model.EndCurveDrag(keep: !e.Canceled);

    // Before the Back button, which Escape would press otherwise.
    private void OnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !Model.IsDraggingCurve)
            return;
        e.Handled = true;
        Model.EndCurveDrag(keep: false);
        _dragged?.CancelDrag();
    }
}
