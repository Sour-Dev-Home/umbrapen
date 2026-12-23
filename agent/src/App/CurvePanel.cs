using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>
/// Puts the middle of each child on a place in the picture, in parts of its width and height: the points of the
/// pressure curve on their line.
/// </summary>
internal sealed class CurvePanel : Panel
{
    /// <summary>From the panel's left, 0..1.</summary>
    public static readonly DependencyProperty RightProperty = Place("Right");

    /// <summary>From the panel's bottom, 0..1.</summary>
    public static readonly DependencyProperty UpProperty = Place("Up");

    public static double GetRight(DependencyObject child) => (double)child.GetValue(RightProperty);

    public static void SetRight(DependencyObject child, double right) => child.SetValue(RightProperty, right);

    public static double GetUp(DependencyObject child) => (double)child.GetValue(UpProperty);

    public static void SetUp(DependencyObject child, double up) => child.SetValue(UpProperty, up);

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // It takes the room it is given, and asks for none.
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            var size = child.DesiredSize;
            child.Arrange(new Rect(
                new Point(
                    (GetRight(child) * finalSize.Width) - (size.Width / 2),
                    ((1 - GetUp(child)) * finalSize.Height) - (size.Height / 2)),
                size));
        }

        return finalSize;
    }

    private static DependencyProperty Place(string name) => DependencyProperty.RegisterAttached(
        name, typeof(double), typeof(CurvePanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsParentArrange));
}
