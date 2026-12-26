using System.Windows;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>
/// The pencil that comes down from the top of the page, and its shadow. It stays above the words below it: with less room
/// it is drawn higher, and with too little it isn't drawn. Its numbers are those of the approved picture, 200 wide.
/// </summary>
internal sealed class PencilView : FrameworkElement
{
    public static readonly DependencyProperty PoseProperty = Drawn(nameof(Pose), PencilPose.None);

    public static readonly DependencyProperty BodyProperty = Drawn<Brush?>(nameof(Body), null);

    public static readonly DependencyProperty TipProperty = Drawn<Brush?>(nameof(Tip), null);

    public static readonly DependencyProperty ShadowProperty = Drawn<Brush?>(nameof(Shadow), null);

    private const double PictureWidth = 200;
    private const double Middle = 80;
    private const double HalfWidth = 22;
    private const double HalfTip = 6.8;
    private const double TipHeight = 21;
    private const double ConeHeight = 68;

    // How far down the tip reaches: alone, before its shadow, and on it.
    private const double AloneAt = 204;
    private const double AboveAt = 154;
    private const double TouchingAt = 138;
    private const double ShadowGap = 16;

    // Free below the tip or the shadow. And some of the pencil's straight part has to be seen, or it is no pencil.
    private const double Below = 12;
    private const double LeastTipAt = ConeHeight + 12;

    /// <summary>What the pencil says.</summary>
    public PencilPose Pose { get => (PencilPose)GetValue(PoseProperty); set => SetValue(PoseProperty, value); }

    public Brush? Body { get => (Brush?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    public Brush? Tip { get => (Brush?)GetValue(TipProperty); set => SetValue(TipProperty, value); }

    public Brush? Shadow { get => (Brush?)GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }

    /// <summary>How far down the tip is in a picture of this height, or null when no pencil fits.</summary>
    internal static double? TipAt(PencilPose pose, double height)
    {
        var (wanted, gap) = pose switch
        {
            PencilPose.Alone => (AloneAt, 0),
            PencilPose.AboveShadow => (AboveAt, ShadowGap),
            PencilPose.Touching => (TouchingAt, 0d),
            _ => (0, 0),
        };
        var at = Math.Min(wanted, height - Below - gap);
        return pose != PencilPose.None && at >= LeastTipAt ? at : null;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (TipAt(Pose, ActualHeight) is not { } tip)
            return;
        var left = ActualWidth - PictureWidth;
        if (Pose != PencilPose.Alone)
        {
            // From its own tip up to the right, and out of the page.
            var at = tip + (Pose == PencilPose.AboveShadow ? ShadowGap : 0);
            Fill(Shadow, new(Middle, at), new(138, at - 42), new(200, at - 70), new(200, at - 36), new(154, at - 14));
        }

        var shoulder = tip - ConeHeight;
        Fill(
            Body, new(Middle - HalfWidth, 0), new(Middle + HalfWidth, 0), new(Middle + HalfWidth, shoulder),
            new(Middle, tip), new(Middle - HalfWidth, shoulder));
        Fill(Tip, new(Middle - HalfTip, tip - TipHeight), new(Middle + HalfTip, tip - TipHeight), new(Middle, tip));

        void Fill(Brush? brush, params ReadOnlySpan<Point> corners)
        {
            var shape = new StreamGeometry();
            using (var pen = shape.Open())
            {
                pen.BeginFigure(corners[0] + new Vector(left, 0), isFilled: true, isClosed: true);
                foreach (var corner in corners[1..])
                    pen.LineTo(corner + new Vector(left, 0), isStroked: false, isSmoothJoin: false);
            }

            shape.Freeze();
            drawingContext.DrawGeometry(brush, null, shape);
        }
    }

    private static DependencyProperty Drawn<T>(string name, T unset) => DependencyProperty.Register(
        name, typeof(T), typeof(PencilView),
        new FrameworkPropertyMetadata(unset, FrameworkPropertyMetadataOptions.AffectsRender));
}
