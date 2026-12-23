using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The picture of the pressure curve: the line, a handle in its middle, and a dot where the Pencil presses now. It only
/// draws; the page takes the mouse and the keys.
/// </summary>
internal sealed class CurveView : FrameworkElement
{
    public static readonly DependencyProperty CurveProperty = DependencyProperty.Register(
        nameof(Curve), typeof(PressureCurve), typeof(CurveView),
        new FrameworkPropertyMetadata(PressureCurve.Normal, FrameworkPropertyMetadataOptions.AffectsRender, OnCurve));

    public static readonly DependencyProperty IsHeldProperty = DependencyProperty.Register(
        nameof(IsHeld), typeof(bool), typeof(CurveView));

    public static readonly DependencyProperty PressingProperty = Drawn(nameof(Pressing), double.NaN);

    public static readonly DependencyProperty HandleSizeProperty = Drawn(nameof(HandleSize), 0d);

    public static readonly DependencyProperty DotSizeProperty = Drawn(nameof(DotSize), 0d);

    public static readonly DependencyProperty LineWidthProperty = Drawn(nameof(LineWidth), 1d);

    public static readonly DependencyProperty LineBrushProperty = Drawn<Brush?>(nameof(LineBrush), null);

    public static readonly DependencyProperty DotBrushProperty = Drawn<Brush?>(nameof(DotBrush), null);

    // How much of the way from the curve before to this one is drawn.
    private static readonly DependencyProperty ProgressProperty = Drawn("Progress", 1d);

    private PressureCurve _from = PressureCurve.Normal;

    public PressureCurve Curve { get => (PressureCurve)GetValue(CurveProperty); set => SetValue(CurveProperty, value); }

    /// <summary>Whether the curve is being dragged. It then follows the mouse without a glide.</summary>
    public bool IsHeld { get => (bool)GetValue(IsHeldProperty); set => SetValue(IsHeldProperty, value); }

    /// <summary>How hard the Pencil presses, 0..1. NaN draws no dot.</summary>
    public double Pressing { get => (double)GetValue(PressingProperty); set => SetValue(PressingProperty, value); }

    public double HandleSize
    {
        get => (double)GetValue(HandleSizeProperty);
        set => SetValue(HandleSizeProperty, value);
    }

    public double DotSize { get => (double)GetValue(DotSizeProperty); set => SetValue(DotSizeProperty, value); }

    public double LineWidth { get => (double)GetValue(LineWidthProperty); set => SetValue(LineWidthProperty, value); }

    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public Brush? DotBrush { get => (Brush?)GetValue(DotBrushProperty); set => SetValue(DotBrushProperty, value); }

    /// <summary>Where the dot is now, or null when nothing presses.</summary>
    public Point? DotPlace => double.IsNaN(Pressing) ? null : Place(OnScreen(), (float)Pressing);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var curve = OnScreen();
        var line = CurveDrawing.Points(curve, ActualWidth, ActualHeight);
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(line[0], isFilled: false, isClosed: false);
            pen.PolyLineTo([.. line.Skip(1)], isStroked: true, isSmoothJoin: true);
        }

        shape.Freeze();
        drawingContext.DrawGeometry(null, new Pen(LineBrush, LineWidth), shape);
        var middle = Place(curve, (curve.Start + curve.End) / 2);
        drawingContext.DrawEllipse(LineBrush, null, middle, HandleSize / 2, HandleSize / 2);
        if (DotPlace is { } dot)
            drawingContext.DrawEllipse(DotBrush, null, dot, DotSize / 2, DotSize / 2);
    }

    private static DependencyProperty Drawn<T>(string name, T unset) => DependencyProperty.Register(
        name, typeof(T), typeof(CurveView),
        new FrameworkPropertyMetadata(unset, FrameworkPropertyMetadataOptions.AffectsRender));

    // A button makes the curve jump, so it glides there.
    private static void OnCurve(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var view = (CurveView)sender;
        view._from = view.Between((PressureCurve)e.OldValue);
        var glides = view.IsVisible && !view.IsHeld && SystemParameters.ClientAreaAnimation;
        view.BeginAnimation(ProgressProperty, !glides ? null : new DoubleAnimation(0, 1, (Duration)view.FindResource("CurveGlide"))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    private PressureCurve OnScreen() => Between(Curve);

    private PressureCurve Between(PressureCurve to)
    {
        var progress = (float)(double)GetValue(ProgressProperty);
        return progress >= 1 ? to : new PressureCurve(
            float.Lerp(_from.Start, to.Start, progress), float.Lerp(_from.End, to.End, progress),
            float.Lerp(_from.Power, to.Power, progress));
    }

    private Point Place(PressureCurve curve, float force) =>
        new(force * ActualWidth, (1 - curve.Apply(force)) * ActualHeight);
}
