using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The picture of the pressure curve: the line, and a dot where the Pencil presses now. It only draws; the page puts
/// the points on it and takes the mouse and the keys.
/// </summary>
internal sealed class CurveView : FrameworkElement
{
    public static readonly DependencyProperty CurveProperty = DependencyProperty.Register(
        nameof(Curve), typeof(PressureCurve), typeof(CurveView),
        new FrameworkPropertyMetadata(PressureCurve.Normal, FrameworkPropertyMetadataOptions.AffectsRender, OnCurve));

    public static readonly DependencyProperty IsHeldProperty = DependencyProperty.Register(
        nameof(IsHeld), typeof(bool), typeof(CurveView));

    public static readonly DependencyProperty PressingProperty = Drawn(nameof(Pressing), double.NaN);

    public static readonly DependencyProperty DotSizeProperty = Drawn(nameof(DotSize), 0d);

    public static readonly DependencyProperty LineWidthProperty = Drawn(nameof(LineWidth), 1d);

    public static readonly DependencyProperty LineBrushProperty = Drawn<Brush?>(nameof(LineBrush), null);

    public static readonly DependencyProperty DotBrushProperty = Drawn<Brush?>(nameof(DotBrush), null);

    public static readonly DependencyProperty ProgressProperty = Drawn(nameof(Progress), 1d);

    // The line that a glide began with, while there is one.
    private Point[] _from = [];

    public PressureCurve Curve { get => (PressureCurve)GetValue(CurveProperty); set => SetValue(CurveProperty, value); }

    /// <summary>Whether the user moves the curve. It then follows without a glide.</summary>
    public bool IsHeld { get => (bool)GetValue(IsHeldProperty); set => SetValue(IsHeldProperty, value); }

    /// <summary>How hard the Pencil presses, 0..1. NaN draws no dot.</summary>
    public double Pressing { get => (double)GetValue(PressingProperty); set => SetValue(PressingProperty, value); }

    public double DotSize { get => (double)GetValue(DotSizeProperty); set => SetValue(DotSizeProperty, value); }

    public double LineWidth { get => (double)GetValue(LineWidthProperty); set => SetValue(LineWidthProperty, value); }

    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public Brush? DotBrush { get => (Brush?)GetValue(DotBrushProperty); set => SetValue(DotBrushProperty, value); }

    /// <summary>
    /// How much of the glide from the curve before to this one is done, 0..1. The new curve's points appear with it.
    /// </summary>
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    /// <summary>Where the dot is now, or null when nothing presses.</summary>
    public Point? DotPlace
    {
        get
        {
            if (double.IsNaN(Pressing))
                return null;
            var place = Progress < 1
                ? new Point(Pressing, HeightAt(OnScreen(Curve), Pressing))
                : CurveDrawing.Place(Curve, (float)Pressing);
            return InPicture(place);
        }
    }

    /// <summary>
    /// The pressure 0..1 of the place on the line that is nearest to this one, or null when none is within reach. The
    /// flat pieces before the start and after the end don't count: no point can be there.
    /// </summary>
    public double? LineAt(Point place, double reach)
    {
        var line = Array.ConvertAll(CurveDrawing.Line(Curve), InPicture);
        (double Distance, double At) nearest = (double.PositiveInfinity, 0);
        for (var i = 1; i < line.Length - 2; i++)
        {
            var piece = line[i + 1] - line[i];
            // How much of the piece is before the place. An empty picture has pieces without a length.
            var part = piece.LengthSquared > 0
                ? Math.Clamp(((place - line[i]) * piece) / piece.LengthSquared, 0, 1)
                : 0;
            var on = line[i] + (part * piece);
            var distance = (place - on).Length;
            if (distance < nearest.Distance)
                nearest = (distance, on.X / ActualWidth);
        }

        return nearest.Distance <= reach ? nearest.At : null;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        IList<Point> line = Progress < 1
            ? Array.ConvertAll(OnScreen(Curve), InPicture)
            : CurveDrawing.Points(Curve, ActualWidth, ActualHeight);
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(line[0], isFilled: false, isClosed: false);
            pen.PolyLineTo([.. line.Skip(1)], isStroked: true, isSmoothJoin: true);
        }

        shape.Freeze();
        drawingContext.DrawGeometry(null, new Pen(LineBrush, LineWidth), shape);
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
        var glides = view.IsVisible && !view.IsHeld && SystemParameters.ClientAreaAnimation;
        if (glides)
            view._from = view.OnScreen((PressureCurve)e.OldValue);
        view.BeginAnimation(ProgressProperty, !glides ? null : new DoubleAnimation(0, 1, (Duration)view.FindResource("CurveGlide"))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    // Corner by corner: two curves can differ in more than a few numbers.
    private Point[] OnScreen(PressureCurve to)
    {
        var line = CurveDrawing.Line(to);
        if (Progress < 1 && _from.Length == line.Length)
        {
            for (var i = 0; i < line.Length; i++)
                line[i] = _from[i] + (Progress * (line[i] - _from[i]));
        }

        return line;
    }

    private static double HeightAt(Point[] line, double at)
    {
        for (var i = 1; i < line.Length; i++)
        {
            if (line[i].X >= at && line[i].X > line[i - 1].X)
            {
                var part = (at - line[i - 1].X) / (line[i].X - line[i - 1].X);
                return line[i - 1].Y + (part * (line[i].Y - line[i - 1].Y));
            }
        }

        return line[^1].Y;
    }

    private Point InPicture(Point place) => new(place.X * ActualWidth, place.Y * ActualHeight);
}
